using Amazon.CDK;
using Amazon.CDK.AWS.Apigatewayv2;
using Amazon.CDK.AWS.CloudFront;
using Amazon.CDK.AWS.CloudFront.Origins;
using Amazon.CDK.AWS.Lambda;
using Amazon.CDK.AWS.Logs;
using Amazon.CDK.AWS.S3;
using Amazon.CDK.AWS.S3.Deployment;
using Amazon.CDK.AwsApigatewayv2Integrations;
using Constructs;

namespace RandCheck.Infra;

public sealed class RandCheckStackProps : StackProps
{
    public required string EnvName { get; init; }

    /// <summary>Folder holding the published Blazor site (dotnet publish output, wwwroot).</summary>
    public required string WebDir { get; init; }

    /// <summary>Folder holding the published API (dotnet publish output).</summary>
    public required string ApiDir { get; init; }

    /// <summary>Folder holding the published collector Lambda (dotnet publish output).</summary>
    public required string CollectorDir { get; init; }

    /// <summary>Whether this environment runs the nightly price collection.</summary>
    public required bool CollectNightly { get; init; }
}

/// <summary>
/// Phase 0 stack: the static website (S3 + CloudFront) and the API (Lambda + API Gateway HTTP API).
/// Everything here fits inside AWS always-free allowances at MVP traffic.
/// </summary>
public sealed class RandCheckStack : Stack
{
    /// <summary>Stores not collected at night, because their bot protection refuses RandCheckBot.</summary>
    private static readonly HashSet<string> PausedStores = new(StringComparer.Ordinal) { "makro", "game" };

    public RandCheckStack(Construct scope, string id, RandCheckStackProps props)
        : base(scope, id, props)
    {
        ArgumentNullException.ThrowIfNull(props);
        var isProd = props.EnvName == "prod";

        // ---- Nightly price collection ----
        // Starts small: 3 grocery categories x 5 listing pages (about 600 products, under 2 hours at 10 s a page).
        var prices = new PriceCollection(this, "Prices", new PriceCollectionProps
        {
            CollectorDir = props.CollectorDir,
            IsProd = isProd,
            CollectNightly = props.CollectNightly,
            // Stores whose bot protection refuses us are paused here until they allow RandCheckBot.
            // 2026-12-16: Makro and Game (both Massmart, PerimeterX) started answering 412 "Are you a human?".
            Seeds = new CategorySeed[]
            {
                new CategorySeed("makro", "https://www.makro.co.za/grocery/staples/pr?sid=73z,bpe", 5),
                new CategorySeed("makro", "https://www.makro.co.za/grocery/packaged-food/pr?sid=73z,u0u", 5),
                new CategorySeed("makro", "https://www.makro.co.za/grocery/snacks-beverages/pr?sid=73z,ujs", 5),

                // Game: 20 products a page, so 5 pages = 100 products per category.
                new CategorySeed("game", "https://www.game.co.za/Groceries-Beverages/Pantry/l/c/G2064", 5),
                new CategorySeed("game", "https://www.game.co.za/Groceries-Beverages/Snacks/l/c/G2077", 5),
                new CategorySeed("game", "https://www.game.co.za/Groceries-Beverages/Beverages/l/c/G2017", 5),

                // Pick n Pay: robots.txt allows bots only 04:00-08:45 UTC, one page every 10 s.
                // 50 products a page x 4 pages x 3 categories = 600 products, about 1 h 45 min.
                new CategorySeed("pnp", "https://www.pnp.co.za/c/food-cupboard-423144840", 4, HourUtc: 4),
                new CategorySeed("pnp", "https://www.pnp.co.za/c/chocolates-chips-and-snacks-423144840", 4, HourUtc: 4),
                new CategorySeed("pnp", "https://www.pnp.co.za/c/beverages-423144840", 4, HourUtc: 4),
            }.Where(seed => !PausedStores.Contains(seed.Store)).ToList(),
        });

        // ---- API ----
        var apiFunction = new Amazon.CDK.AWS.Lambda.Function(this, "ApiFunction", new Amazon.CDK.AWS.Lambda.FunctionProps
        {
            Runtime = Runtime.DOTNET_10,
            Handler = "RandCheck.Api",
            Code = Code.FromAsset(props.ApiDir),
            MemorySize = 512,
            Timeout = Duration.Seconds(10),
            Architecture = Architecture.ARM_64,
            Environment = new Dictionary<string, string> { ["TABLE_NAME"] = prices.Table.TableName },
            LogGroup = new LogGroup(this, "ApiLogs", new LogGroupProps
            {
                Retention = RetentionDays.ONE_WEEK,
                RemovalPolicy = RemovalPolicy.DESTROY,
            }),
        });

        prices.Table.GrantReadData(apiFunction);

        var httpApi = new HttpApi(this, "HttpApi", new HttpApiProps
        {
            DefaultIntegration = new HttpLambdaIntegration("ApiIntegration", apiFunction),
            CorsPreflight = new CorsPreflightOptions
            {
                AllowOrigins = ["*"],
                AllowMethods = [CorsHttpMethod.GET],
            },
        });

        // ---- Website ----
        var siteBucket = new Bucket(this, "SiteBucket", new BucketProps
        {
            BlockPublicAccess = BlockPublicAccess.BLOCK_ALL,
            Encryption = BucketEncryption.S3_MANAGED,
            EnforceSSL = true,
            RemovalPolicy = isProd ? RemovalPolicy.RETAIN : RemovalPolicy.DESTROY,
            AutoDeleteObjects = !isProd,
        });

        var distribution = new Amazon.CDK.AWS.CloudFront.Distribution(this, "SiteDistribution", new DistributionProps
        {
            DefaultRootObject = "index.html",
            DefaultBehavior = new BehaviorOptions
            {
                Origin = S3BucketOrigin.WithOriginAccessControl(siteBucket),
                ViewerProtocolPolicy = ViewerProtocolPolicy.REDIRECT_TO_HTTPS,
            },
            // Blazor handles routing in the browser, so unknown paths load the app.
            ErrorResponses =
            [
                new ErrorResponse { HttpStatus = 403, ResponseHttpStatus = 200, ResponsePagePath = "/index.html" },
                new ErrorResponse { HttpStatus = 404, ResponseHttpStatus = 200, ResponsePagePath = "/index.html" },
            ],
            PriceClass = PriceClass.PRICE_CLASS_ALL,
        });

        new BucketDeployment(this, "DeploySite", new BucketDeploymentProps
        {
            // config.json tells the website where the API is; it is written here because the URL is only known at deploy time.
            Sources =
            [
                Source.Asset(props.WebDir),
                Source.JsonData("config.json", new Dictionary<string, object> { ["apiBaseUrl"] = httpApi.Url ?? string.Empty }),
            ],
            DestinationBucket = siteBucket,
            Distribution = distribution,
            DistributionPaths = ["/*"],
        });

        new CfnOutput(this, "SiteUrl", new CfnOutputProps { Value = $"https://{distribution.DistributionDomainName}" });
        new CfnOutput(this, "ApiUrl", new CfnOutputProps { Value = httpApi.Url ?? string.Empty });
    }
}
