using System.Diagnostics;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TerribleSettingsAuditor.Interfaces;
using TerribleSettingsAuditor.Models;
using TerribleSettingsAuditor.Services;

namespace TerribleSettingsAuditor;

/// <summary>
///  DANGER: LOCAL DEVELOPMENT ONLY. This endpoint exposes the application's configuration over HTTP
///  (setting names, fully exposed values, and the visible part of masked secrets). It must NEVER run in production.
///  <para>
///   A private HTTP endpoint that returns the TSA screening report as JSON, used by the .NET Aspire dashboard
///   ("TSA Report" command). Six independent gates must all pass, or the route is not mapped / returns 404:
///  </para>
///  <list type="number">
///   <item>The caller wraps <c>app.MapTsaReport()</c> in <c>#if DEBUG</c>, so Release builds never reference it.</item>
///   <item>The app's entry assembly is a Debug build (optimizations disabled). Release builds never map it.</item>
///   <item>The environment is Development. There is no override.</item>
///   <item>The key comes from the <c>TSA__ReportKey</c> environment variable only (never appsettings, user secrets,
///         Key Vault or App Configuration) and is at least <see cref="MinimumKeyLength"/> characters.
///         The Aspire AppHost generates a new 256-bit random key on every local run and never in publish mode.</item>
///   <item>The request comes from the same machine (loopback) and has no proxy forwarding headers.</item>
///   <item>The request sends the key in the <c>X-TSA-Report-Key</c> header (constant-time comparison).</item>
///  </list>
/// </summary>
public static class TsaEndpoints
{
    /// <summary>
    ///  Environment variable holding the report key. Only read from the process environment.
    /// </summary>
    public const string ReportKeyEnvironmentVariable = "TSA__ReportKey";

    /// <summary>
    ///  Request header that must contain the report key.
    /// </summary>
    public const string ReportKeyHeader = "X-TSA-Report-Key";

    /// <summary>
    ///  Default route for the report.
    /// </summary>
    public const string DefaultReportPath = "/_tsa/report";

    /// <summary>
    ///  Minimum key length. The Aspire AppHost generates 64 hex characters (256 bits).
    /// </summary>
    public const int MinimumKeyLength = 32;

    // a request carrying any of these went through a proxy, so "loopback" can't be trusted
    private static readonly string[] ForwardingHeaders =
    {
        "X-Forwarded-For", "X-Forwarded-Host", "X-Forwarded-Proto", "X-Real-IP", "Forwarded", "X-Original-For"
    };

    /// <summary>
    ///  Maps the private TSA report endpoint for local development. Does nothing (returns null)
    ///  unless every guard listed on <see cref="TsaEndpoints"/> passes.
    /// </summary>
    /// <returns>The endpoint builder, or null when the endpoint was not mapped.</returns>
    public static IEndpointConventionBuilder? MapTsaReport(this IEndpointRouteBuilder endpoints, string pattern = DefaultReportPath)
    {
        var services = endpoints.ServiceProvider;
        var environment = services.GetRequiredService<IHostEnvironment>();
        var logger = services.GetService<ILoggerFactory>()?.CreateLogger(typeof(TsaEndpoints).FullName!);

        // 1. debug builds only
        if (IsDebugBuild(Assembly.GetEntryAssembly()) == false)
        {
            return null;
        }

        // 2. development only, no override
        if (environment.IsDevelopment() == false)
        {
            return null;
        }

        // 3. key from the process environment only, with a minimum length
        string? reportKey = Environment.GetEnvironmentVariable(ReportKeyEnvironmentVariable);
        if (string.IsNullOrWhiteSpace(reportKey))
        {
            return null;
        }

        if (reportKey!.Trim().Length < MinimumKeyLength)
        {
            logger?.LogWarning("TSA report endpoint NOT mapped: {Variable} is shorter than {MinimumKeyLength} characters.", ReportKeyEnvironmentVariable, MinimumKeyLength);
            return null;
        }

        byte[] expectedKey = Encoding.UTF8.GetBytes(reportKey.Trim());

        logger?.LogWarning("DANGER: TSA report endpoint mapped at {Pattern}. It exposes this app's configuration over HTTP (Debug build, Development, loopback only, keyed). This must NEVER happen in production.", pattern);

        // metric for alerting: tsa.report.endpoint.enabled = 1 for as long as this app runs
        OTel.RecordEndpointMapped(pattern, environment.EnvironmentName);

        return endpoints.MapGet(pattern, async (HttpContext context) =>
            {
                // 4. same machine only, and not via a proxy
                if (IsDirectLoopbackRequest(context) == false)
                {
                    OTel.RecordRejected("not_loopback");
                    return Results.NotFound();
                }

                // 5. key must match; a wrong or missing key looks exactly like a missing route
                string? providedKey = context.Request.Headers[ReportKeyHeader];

                if (string.IsNullOrEmpty(providedKey)
                    || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(providedKey), expectedKey))
                {
                    OTel.RecordRejected("invalid_key");
                    return Results.NotFound();
                }

                var tsa = context.RequestServices.GetRequiredService<ITSA>();

                var screeningOptions = new ScreeningOptions()
                {
                    Assemblies = AppDomain.CurrentDomain.GetAssemblies(),
                    Quiet = true,
                    NoJoke = true
                };

                var stopwatch = Stopwatch.StartNew();
                var screeningReport = await tsa.ScreenAsync(context.RequestServices, screeningOptions, context.RequestAborted);
                stopwatch.Stop();

                // metrics: request count, screening duration, settings total/failed per section
                OTel.RecordReport(screeningReport, stopwatch.Elapsed);

                // never cache a settings report
                context.Response.Headers.CacheControl = "no-store";

                return Results.Text(TsaCliService.ToJson(screeningReport), "application/json", Encoding.UTF8);
            })
            .ExcludeFromDescription();
    }

    /// <summary>
    ///  True when the assembly was compiled with optimizations disabled (a Debug build).
    /// </summary>
    private static bool IsDebugBuild(Assembly? assembly)
    {
        var debuggable = assembly?.GetCustomAttribute<DebuggableAttribute>();
        return debuggable?.IsJITOptimizerDisabled == true;
    }

    private static bool IsDirectLoopbackRequest(HttpContext context)
    {
        IPAddress? remote = context.Connection.RemoteIpAddress;

        if (remote == null || IPAddress.IsLoopback(remote) == false)
        {
            return false;
        }

        foreach (var header in ForwardingHeaders)
        {
            if (context.Request.Headers.ContainsKey(header))
            {
                return false;
            }
        }

        return true;
    }
}
