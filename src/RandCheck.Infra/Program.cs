using Amazon.CDK;
using RandCheck.Infra;

var app = new App();

// "dev" or "prod", passed with: cdk deploy -c env=prod
var envName = app.Node.TryGetContext("env") as string ?? "dev";

new RandCheckStack(app, $"RandCheck-{envName}", new RandCheckStackProps
{
    EnvName = envName,
    WebDir = app.Node.TryGetContext("webDir") as string ?? "artifacts/web/wwwroot",
    ApiDir = app.Node.TryGetContext("apiDir") as string ?? "artifacts/api",
    Env = new Amazon.CDK.Environment
    {
        Account = System.Environment.GetEnvironmentVariable("CDK_DEFAULT_ACCOUNT"),
        Region = System.Environment.GetEnvironmentVariable("CDK_DEFAULT_REGION"),
    },
});

app.Synth();
