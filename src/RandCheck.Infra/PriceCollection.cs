using Amazon.CDK;
using Amazon.CDK.AWS.DynamoDB;
using Amazon.CDK.AWS.Events;
using Amazon.CDK.AWS.Events.Targets;
using Amazon.CDK.AWS.Lambda;
using Amazon.CDK.AWS.Lambda.EventSources;
using Amazon.CDK.AWS.Logs;
using Amazon.CDK.AWS.SQS;
using Constructs;

namespace RandCheck.Infra;

/// <summary>
/// A category the nightly run starts from, how many listing pages to follow, and the UTC hour to
/// start (some stores only allow bots at certain hours: Pick n Pay's robots.txt says 04:00-08:45 UTC).
/// </summary>
public sealed record CategorySeed(string Store, string Url, int MaxPages, int HourUtc = 0);

public sealed class PriceCollectionProps
{
    public required string CollectorDir { get; init; }

    public required bool IsProd { get; init; }

    /// <summary>Whether the nightly schedule is switched on in this environment.</summary>
    public required bool CollectNightly { get; init; }

    public required IReadOnlyList<CategorySeed> Seeds { get; init; }
}

/// <summary>
/// Nightly price collection, sized to stay inside the AWS always-free allowances:
/// a DynamoDB table in provisioned mode (5 read and 5 write units of the free 25 each),
/// a FIFO queue so each store is fetched one page at a time, a collector Lambda,
/// and a schedule that queues the starting categories at 02:00 South African time.
/// </summary>
public sealed class PriceCollection : Construct
{
    public PriceCollection(Construct scope, string id, PriceCollectionProps props)
        : base(scope, id)
    {
        ArgumentNullException.ThrowIfNull(props);

        // Provisioned capacity, not on-demand: on-demand has no always-free allowance.
        // Keep the total across all tables and indexes at or under 25 read and 25 write units.
        Table = new Table(this, "Offers", new TableProps
        {
            PartitionKey = new Amazon.CDK.AWS.DynamoDB.Attribute { Name = "pk", Type = AttributeType.STRING },
            SortKey = new Amazon.CDK.AWS.DynamoDB.Attribute { Name = "sk", Type = AttributeType.STRING },
            BillingMode = BillingMode.PROVISIONED,
            ReadCapacity = 5,
            WriteCapacity = 5,
            RemovalPolicy = props.IsProd ? RemovalPolicy.RETAIN : RemovalPolicy.DESTROY,
        });

        // Sparse index: only LATEST items carry storeId, so the API can read every current offer
        // without touching the growing price history. Table 5/5 + index 5/5 = 10/10 of the free 25/25.
        Table.AddGlobalSecondaryIndex(new GlobalSecondaryIndexProps
        {
            IndexName = "byStore",
            PartitionKey = new Amazon.CDK.AWS.DynamoDB.Attribute { Name = "storeId", Type = AttributeType.STRING },
            SortKey = new Amazon.CDK.AWS.DynamoDB.Attribute { Name = "storeProductId", Type = AttributeType.STRING },
            ProjectionType = ProjectionType.ALL,
            ReadCapacity = 5,
            WriteCapacity = 5,
        });

        var deadLetters = new Queue(this, "CollectDeadLetters", new QueueProps
        {
            Fifo = true,
            RetentionPeriod = Duration.Days(14),
        });

        // FIFO with one message group per store: a store's pages are handled strictly one at a time.
        // Content-based deduplication lets the schedule send jobs without a deduplication id.
        var queue = new Queue(this, "CollectQueue", new QueueProps
        {
            Fifo = true,
            ContentBasedDeduplication = true,
            VisibilityTimeout = Duration.Minutes(6),
            RetentionPeriod = Duration.Days(1),
            DeadLetterQueue = new DeadLetterQueue { Queue = deadLetters, MaxReceiveCount = 3 },
        });

        var collector = new Amazon.CDK.AWS.Lambda.Function(this, "Collector", new Amazon.CDK.AWS.Lambda.FunctionProps
        {
            Runtime = Runtime.DOTNET_10,
            Handler = "RandCheck.CollectorFunction::RandCheck.CollectorFunction.Handler::HandleAsync",
            Code = Code.FromAsset(props.CollectorDir),
            Architecture = Architecture.ARM_64,
            MemorySize = 512,
            Timeout = Duration.Seconds(60),
            Environment = new Dictionary<string, string>
            {
                ["TABLE_NAME"] = Table.TableName,
                ["QUEUE_URL"] = queue.QueueUrl,
            },
            LogGroup = new LogGroup(this, "CollectorLogs", new Amazon.CDK.AWS.Logs.LogGroupProps
            {
                Retention = RetentionDays.ONE_WEEK,
                RemovalPolicy = RemovalPolicy.DESTROY,
            }),
        });

        Table.GrantWriteData(collector);
        queue.GrantSendMessages(collector);
        collector.AddEventSource(new SqsEventSource(queue, new SqsEventSourceProps
        {
            BatchSize = 1,
            ReportBatchItemFailures = true,
        }));

        if (props.CollectNightly)
        {
            // An EventBridge rule takes at most 5 targets, so each store gets its own rule(s).
            // The first keeps the original id so the existing rule is not replaced.
            var chunks = props.Seeds
                .GroupBy(seed => (seed.Store, seed.HourUtc))
                .SelectMany(store => store.Chunk(5).Select((seeds, i) => (store.Key.Store, store.Key.HourUtc, Index: i, Seeds: seeds)))
                .ToList();

            for (var c = 0; c < chunks.Count; c++)
            {
                var (store, hourUtc, index, seeds) = chunks[c];
                var ruleId = c == 0 ? "Nightly" : $"Nightly-{store}-{index + 1}";
                var nightly = new Rule(this, ruleId, new RuleProps
                {
                    // HourUtc 0 = 02:00 in South Africa.
                    Schedule = Schedule.Cron(new CronOptions { Minute = "0", Hour = hourUtc.ToString(System.Globalization.CultureInfo.InvariantCulture) }),
                    Description = $"Queues {store}'s starting category pages for the nightly price collection.",
                });

                foreach (var seed in seeds)
                {
                    nightly.AddTarget(new SqsQueue(queue, new SqsQueueProps
                    {
                        MessageGroupId = seed.Store,
                        Message = RuleTargetInput.FromObject(new Dictionary<string, object>
                        {
                            ["store"] = seed.Store,
                            ["url"] = seed.Url,
                            ["kind"] = "Listing",
                            ["page"] = 1,
                            ["maxPages"] = seed.MaxPages,
                        }),
                    }));
                }
            }
        }

        new CfnOutput(this, "CollectQueueUrl", new CfnOutputProps { Value = queue.QueueUrl });
        new CfnOutput(this, "OffersTableName", new CfnOutputProps { Value = Table.TableName });
    }

    public Table Table { get; }
}
