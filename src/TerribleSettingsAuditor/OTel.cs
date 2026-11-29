using System.Diagnostics.Metrics;
using TerribleSettingsAuditor.Models;

namespace TerribleSettingsAuditor;

/// <summary>
///  OpenTelemetry instrumentation for Terrible Settings Auditor (internal).
///  Apps export it with <c>metrics.AddTerribleSettingsAuditor()</c> (see <see cref="Builder"/>).
///  Only counts are recorded, never setting values.
/// </summary>
internal static class OTel
{
    /// <summary>
    ///  Meter name for TSA metrics.
    /// </summary>
    internal const string MeterName = "TerribleSettingsAuditor";

    internal static readonly Meter Meter = new(MeterName, TsaVersion.Current);

    /// <summary>
    ///  tsa.screenings: screenings run, tagged with tsa.outcome (pass, fail).
    /// </summary>
    internal static readonly Counter<long> Screenings = Meter.CreateCounter<long>(
        "tsa.screenings",
        unit: "{screening}",
        description: "Settings screenings run, by outcome.");

    /// <summary>
    ///  tsa.screening.duration: how long a screening took, tagged with tsa.outcome (pass, fail).
    /// </summary>
    internal static readonly Histogram<double> ScreeningDuration = Meter.CreateHistogram<double>(
        "tsa.screening.duration",
        unit: "s",
        description: "Time taken to screen the app's settings."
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

    // settings counts from the most recent screening, per configuration section
    private static volatile SectionCounts[] _lastScreening = Array.Empty<SectionCounts>();

    static OTel()
    {
        Meter.CreateObservableGauge(
            "tsa.settings.total",
            () => Observe(s => s.Total),
            unit: "{setting}",
            description: "Settings audited in the most recent screening, per configuration section.");

        Meter.CreateObservableGauge(
            "tsa.settings.failed",
            () => Observe(s => s.Failed),
            unit: "{setting}",
            description: "Settings that failed in the most recent screening, per configuration section.");
    }

    internal static void RecordScreening(ScreeningReport report, TimeSpan duration)
    {
        var outcome = new KeyValuePair<string, object?>("tsa.outcome", report.Pass ? "pass" : "fail");

        Screenings.Add(1, outcome);
        ScreeningDuration.Record(duration.TotalSeconds, outcome);

        _lastScreening = report.Configuration
            .Select(c => new SectionCounts(
                c.Name ?? "(unknown)",
                c.Properties.Count,
                c.Properties.Count(p => !p.Pass)))
            .ToArray();
    }

    private static IEnumerable<Measurement<int>> Observe(Func<SectionCounts, int> value)
    {
        foreach (var section in _lastScreening)
        {
            yield return new Measurement<int>(value(section),
                new KeyValuePair<string, object?>("tsa.configuration", section.Configuration));
        }
    }

    private sealed record SectionCounts(string Configuration, int Total, int Failed);
}
