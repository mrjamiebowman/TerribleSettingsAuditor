using Microsoft.Extensions.Diagnostics.HealthChecks;
using Scalar.AspNetCore;
using TerribleSettingsAuditor;
using TerribleSettingsAuditor.SampleApp.Configuration;
using TerribleSettingsAuditor.SampleApp.HealthChecks;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddOpenApi();

/****************************************/
/*            configuration             */
/****************************************/

builder.Configuration
    .AddJsonFile("appsettings.json", optional: false, reloadOnChange: true)
    .AddUserSecrets<Program>(optional: true)
    .AddEnvironmentVariables()
    .AddJsonFile("appsettings.overrides.json", optional: true, reloadOnChange: true);

////// this is one way to validate configuration but it only validates on run...
////// if we want to see this in a CI/CD pipeline then TSA is the way to go!
//builder.Services
//    .AddOptions<ApplicationOptions>()
//    .Bind(builder.Configuration.GetSection(ApplicationOptions.Position))
//    .ValidateDataAnnotations()
//    .ValidateOnStart()
//;

//builder.Services
//    .AddOptions<BadConfiguration>()
//    .Bind(builder.Configuration.GetSection(BadConfiguration.Position))
//    .ValidateDataAnnotations()
//    .ValidateOnStart();

/****************************************/
/*     tsa (future approach)            */
/****************************************/

//builder.Services
//    .AddOptions<ApplicationOptions>()
//    .Bind(builder.Configuration.GetSection(ApplicationOptions.Position))
//    .ValidateDataAnnotations()
//    .ValidateWithTsa();

//builder.Services
//    .AddOptions<BadConfiguration>()
//    .Bind(builder.Configuration.GetSection(BadConfiguration.Position))
//    .ValidateDataAnnotations()
//    .ValidateWithTsa();

/****************************************/
/*                tsa                   */
/****************************************/

builder.Services.Configure<AzureAppConfigOptions>(builder.Configuration.GetSection(AzureAppConfigOptions.Position));

// configuration (singleton)
DatabaseConfiguration databaseConfiguration = new DatabaseConfiguration();
builder.Configuration.GetSection(DatabaseConfiguration.Position).Bind(databaseConfiguration);
builder.Services.AddSingleton(databaseConfiguration);

// configuration (ioptions)
builder.Services.Configure<ApplicationOptions>(builder.Configuration.GetSection(ApplicationOptions.Position));

// configuration (snapshot)
builder.Services.Configure<BadConfiguration>(builder.Configuration.GetSection(BadConfiguration.Position));

// configuration (ioptions)
builder.Services.Configure<HealthChecksConfiguration>(builder.Configuration.GetSection(HealthChecksConfiguration.Position));

// configuration (ioptions, with a sub-class)
builder.Services.Configure<EmailConfiguration>(builder.Configuration.GetSection(EmailConfiguration.Position));

/****************************************/
/*            health checks             */
/****************************************/

builder.Services
    .AddHealthChecks()
    .AddCheck(
        "sql",
        new SqlConnectionHealthCheck(databaseConfiguration.ConnectionStringSampleApp, timeout: TimeSpan.FromSeconds(3)),
        failureStatus: HealthStatus.Unhealthy,
        tags: new[] { "tsa", "db", "ready" });

/****************************************/
/*      service defaults (aspire)       */
/****************************************/

// opentelemetry (logs, metrics, traces -> OTLP when OTEL_EXPORTER_OTLP_ENDPOINT is set, i.e. under Aspire),
// default health checks, service discovery and http resilience.
builder.AddServiceDefaults();

// tsa metrics (incl. tsa.report.endpoint.enabled, which should be alerted on). register in every environment.
builder.Services.AddOpenTelemetry()
    .WithMetrics(metrics => metrics.AddTerribleSettingsAuditor());

/****************************************/
/*                tsa                   */
/****************************************/

builder.AddTerribleSettingsAuditor();

var app = builder.Build();

/****************************************/
/*                tsa                   */
/****************************************/

// uses the pipeline to validate settings and show the results in a screen if there are any issues.
// If there are issues and AbortScreenFailure is true then the app will exit with a non-zero exit code.
// If there are no issues or if ScreenOnStartup is false then this will do nothing.
// CLI commands always win over settings.
await app.UseTerribleSettingsAuditorAsync(args);

// health checks: /health (all checks, incl. sql) and /alive (liveness). development only.
app.MapDefaultEndpoints();

// tsa: private report for the Aspire dashboard ("TSA Report" command).
// not even referenced in Release builds. in Debug it is still only mapped in Development,
// when the Aspire AppHost provides a key (TSA__ReportKey), and only answers loopback requests.
#if DEBUG
app.MapTsaReport();
#endif

// scalar
app.MapOpenApi();
app.MapScalarApiReference();

app.UseHttpsRedirection();
app.UseAuthorization();
app.MapControllers();

try
{
    await app.RunAsync();
} catch (Exception)
{
    throw;
}

public partial class Program
{

}