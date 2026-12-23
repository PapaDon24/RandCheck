using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Amazon.DynamoDBv2;
using Amazon.Lambda.Core;
using Amazon.Lambda.Serialization.SystemTextJson;
using Amazon.Lambda.SQSEvents;
using Amazon.SQS;
using Amazon.SQS.Model;
using RandCheck.Collectors;
using RandCheck.Collectors.Stores.Game;
using RandCheck.Collectors.Stores.Makro;
using RandCheck.Collectors.Stores.PickNPay;
using RandCheck.Storage;

[assembly: LambdaSerializer(typeof(DefaultLambdaJsonSerializer))]

namespace RandCheck.CollectorFunction;

/// <summary>
/// Handles one queued <see cref="CollectJob"/> at a time. The queue is FIFO with one message
/// group per store, so each store is collected strictly one page after another, and each
/// invocation lasts at least <see cref="MinSpacing"/> so the store sees a slow, steady pace.
/// </summary>
public sealed class Handler : IDisposable
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly TimeSpan MinSpacing = TimeSpan.FromSeconds(10);

    private readonly CollectorWorker _worker;
    private readonly AmazonSQSClient _sqs;
    private readonly HttpClient _http;
    private readonly PoliteFetcher _fetcher;
    private readonly AmazonDynamoDBClient _dynamo;
    private readonly string _queueUrl;

    public Handler()
    {
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        _fetcher = new PoliteFetcher(_http, new FetcherOptions { MinDelay = MinSpacing });
        _dynamo = new AmazonDynamoDBClient();
        var store = new DynamoOfferStore(_dynamo, Environment.GetEnvironmentVariable("TABLE_NAME")
            ?? throw new InvalidOperationException("TABLE_NAME is not set."));
        _worker = new CollectorWorker(_fetcher, store, [new MakroAdapter(), new GameAdapter(), new PickNPayAdapter()]);
        _sqs = new AmazonSQSClient();
        _queueUrl = Environment.GetEnvironmentVariable("QUEUE_URL")
            ?? throw new InvalidOperationException("QUEUE_URL is not set.");
    }

    public async Task<SQSBatchResponse> HandleAsync(SQSEvent sqsEvent, ILambdaContext context)
    {
        ArgumentNullException.ThrowIfNull(sqsEvent);
        ArgumentNullException.ThrowIfNull(context);
        var failures = new List<SQSBatchResponse.BatchItemFailure>();

        foreach (var message in sqsEvent.Records)
        {
            var timer = Stopwatch.StartNew();
            try
            {
                var job = JsonSerializer.Deserialize<CollectJob>(message.Body, Json)
                    ?? throw new InvalidOperationException("Empty job.");
                var result = await _worker.RunAsync(job).ConfigureAwait(false);
                await QueueAsync(result.FollowUps).ConfigureAwait(false);
                context.Logger.LogInformation($"{result.Note} Queued {result.FollowUps.Count} more.");
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException or AmazonDynamoDBException or AmazonSQSException)
            {
                context.Logger.LogError($"Job failed and will be retried: {ex.Message}");
                failures.Add(new SQSBatchResponse.BatchItemFailure { ItemIdentifier = message.MessageId });
            }

            var remaining = MinSpacing - timer.Elapsed;
            if (remaining > TimeSpan.Zero)
            {
                await Task.Delay(remaining).ConfigureAwait(false);
            }
        }

        return new SQSBatchResponse(failures);
    }

    private async Task QueueAsync(IReadOnlyList<CollectJob> jobs)
    {
        foreach (var chunk in jobs.Chunk(10))
        {
            var entries = chunk.Select((job, i) => new SendMessageBatchRequestEntry
            {
                Id = i.ToString(System.Globalization.CultureInfo.InvariantCulture),
                MessageBody = JsonSerializer.Serialize(job, Json),
                MessageGroupId = job.Store,
                MessageDeduplicationId = DeduplicationId(job),
            }).ToList();

            var response = await _sqs.SendMessageBatchAsync(new SendMessageBatchRequest { QueueUrl = _queueUrl, Entries = entries })
                .ConfigureAwait(false);
            if (response.Failed is { Count: > 0 } failed)
            {
                throw new InvalidOperationException($"Could not queue {failed.Count} jobs: {failed[0].Message}");
            }
        }
    }

    /// <summary>The same page is queued at most once per day, even if two listings link to it.</summary>
    internal static string DeduplicationId(CollectJob job)
    {
        var key = $"{job.Kind}|{job.Url}|{DateTime.UtcNow:yyyy-MM-dd}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
    }

    public void Dispose()
    {
        _fetcher.Dispose();
        _http.Dispose();
        _dynamo.Dispose();
        _sqs.Dispose();
    }
}
