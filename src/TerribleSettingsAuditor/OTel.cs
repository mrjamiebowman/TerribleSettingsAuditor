using System.Diagnostics.Metrics;
using TerribleSettingsAuditor.Models;

namespace TerribleSettingsAuditor;

/// <summary>
///  OpenTelemetry instrumentation for Terrible Settings Auditor (internal).
///  Apps export it with <c>metrics.AddTerribleSettingsAuditor()</c> (see <see cref="Builder"/>).
/// </summary>
internal static class OTel
{
    /// <summary>
    ///  Meter name for TSA metrics.
    /// </summary>
    internal const string MeterName = "TerribleSettingsAuditor";

    internal static readonly Meter Meter = new(MeterName, TsaVersion.Current);

    /// <summary>
    ///  tsa.report.requests: calls to the report endpoint, tagged with tsa.outcome
    ///  (pass, fail, rejected) and, for rejections, tsa.reject_reason (not_loopback, invalid_key).
    /// </summary>
    internal static readonly Counter<long> ReportRequests = Meter.CreateCounter<long>(
        "tsa.report.requests",
        unit: "{request}",
        description: "Calls to the TSA report endpoint, by outcome.");

    /// <summary>
    ///  tsa.report.duration: how long a screening took, tagged with tsa.outcome (pass, fail).
    /// </summary>
    internal static readonly Histogram<double> ReportDuration = Meter.CreateHistogram<double>(
        "tsa.report.duration",
        unit: "s",
        description: "Time taken to screen the app's settings for a report."
#if NET9_0_OR_GREATER
        // second-based buckets (same as ASP.NET Core's http.server.request.duration). without this,
        // OpenTelemetry's default buckets (0, 5, 10, 25...) are millisecond-sized and everything lands in 0-5s.
        , tags: null
        , advice: new InstrumentAdvice<double>()
        {
            HistogramBucketBoundaries = [0.005, 0.01, 0.025, 0.05, 0.075, 0.1, 0.25, 0.5, 0.75, 1, 2.5, 5, 7.5, 10]
        }
#endif
        );

    // settings counts from the most recent report, per configuration section
    private static volatile SectionCounts[] _lastReport = Array.Empty<SectionCounts>();

    // set when MapTsaReport() maps the report route (endpoint path + environment)
    private static volatile EndpointInfo? _endpoint;

    static OTel()
    {
        // ALERT ON THIS. 1 while the report endpoint is mapped in a running app, reported every export interval.
        // the endpoint exposes configuration and must never run in production: any value > 0 outside a
        // developer machine is an incident. absence of the metric is the normal, safe state.
        Meter.CreateObservableGauge(
            "tsa.report.endpoint.enabled",
            ObserveEndpoint,
            unit: "{endpoint}",
            description: "1 while the TSA report endpoint (which exposes configuration) is mapped. Alert on any value > 0 outside local development.");

        Meter.CreateObservableGauge(
            "tsa.settings.total",
            () => Observe(s => s.Total),
            unit: "{setting}",
            description: "Settings audited in the most recent report, per configuration section.");

        Meter.CreateObservableGauge(
            "tsa.settings.failed",
            () => Observe(s => s.Failed),
            unit: "{setting}",
            description: "Settings that failed in the most recent report, per configuration section.");
    }

    /// <summary>
    ///  Marks the report endpoint as mapped, so tsa.report.endpoint.enabled reports 1 from now on.
    /// </summary>
    internal static void RecordEndpointMapped(string path, string environment)
    {
        _endpoint = new EndpointInfo(path, environment);
    }

    private static IEnumerable<Measurement<int>> ObserveEndpoint()
    {
        var endpoint = _endpoint;

        if (endpoint == null)
        {
            yield break;
        }

        yield return new Measurement<int>(1,
            new KeyValuePair<string, object?>("url.path", endpoint.Path),
            new KeyValuePair<string, object?>("deployment.environment.name", endpoint.Environment),
            new KeyValuePair<string, object?>("host.name", Environment.MachineName));
    }

    internal static void RecordRejected(string reason)
    {
        ReportRequests.Add(1,
            new KeyValuePair<string, object?>("tsa.outcome", "rejected"),
            new KeyValuePair<string, object?>("tsa.reject_reason", reason));
    }

    internal static void RecordReport(ScreeningReport report, TimeSpan duration)
    {
        var outcome = new KeyValuePair<string, object?>("tsa.outcome", report.Pass ? "pass" : "fail");

        ReportRequests.Add(1, outcome);
        ReportDuration.Record(duration.TotalSeconds, outcome);

        _lastReport = report.Configuration
            .Select(c => new SectionCounts(
                c.Name ?? "(unknown)",
                c.Properties.Count,
                c.Properties.Count(p => !p.Pass)))
            .ToArray();
    }

    private static IEnumerable<Measurement<int>> Observe(Func<SectionCounts, int> value)
    {
        foreach (var section in _lastReport)
        {
            yield return new Measurement<int>(value(section),
                new KeyValuePair<string, object?>("tsa.configuration", section.Configuration));
        }
    }

    private sealed record SectionCounts(string Configuration, int Total, int Failed);

    private sealed record EndpointInfo(string Path, string Environment);
}
