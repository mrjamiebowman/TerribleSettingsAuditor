using Microsoft.Extensions.Logging.Abstractions;
using TerribleSettingsAuditor.Configuration;
using TerribleSettingsAuditor.Core.Tests.Unit.Infrastructure;
using TerribleSettingsAuditor.Core.Tests.Unit.TestModels;
using TerribleSettingsAuditor.Interfaces;
using TerribleSettingsAuditor.Models;
using TerribleSettingsAuditor.Services;

namespace TerribleSettingsAuditor.Core.Tests.Unit.Reports;

/// <summary>
///  The console report (tsa --screen): TsaCliService.ShowReport and the table writer.
/// </summary>
[Collection(ConsoleCollection.Name)]
public class ConsoleReportTest
{
    private sealed class RecordingTableWriter : ITsaConsoleTableWriter
    {
        public List<List<ReportItem>> Tables { get; } = new();

        public void WriteConfigTable(List<ReportItem> reportItems) => Tables.Add(reportItems);
    }

    private static (string Output, RecordingTableWriter Writer) ShowReport(ScreeningReport report)
    {
        var writer = new RecordingTableWriter();
        var service = new TsaCliService(NullLogger<ITsaCliService>.Instance, writer, new TsaConfiguration());

        using var console = new ConsoleCapture();
        service.ShowReport(report, new ScreeningOptions() { Quiet = true });

        return (console.Output, writer);
    }

    [Fact]
    public async Task ShowReport_OneTablePerSection_InReportOrder()
    {
        var result = await ScreeningHarness.RunValidAsync();

        var (output, writer) = ShowReport(result.Report);

        Assert.Equal(5, writer.Tables.Count);

        string[] expectedOrder = { nameof(PinnedOptions), nameof(FirstOptions), nameof(ReportOptions), nameof(SecretsOptions), nameof(UnorderedOptions) };
        var positions = expectedOrder.Select(name => output.IndexOf($"Luggage: {name},", StringComparison.Ordinal)).ToList();

        Assert.All(positions, p => Assert.True(p >= 0));
        Assert.Equal(positions.OrderBy(p => p).ToList(), positions);
    }

    [Fact]
    public async Task ShowReport_MapsPropertiesToRows()
    {
        var settings = TestSettings.Valid();
        settings.Remove("ReportOptions:Title");
        var result = await ScreeningHarness.RunAsync(settings);

        var (_, writer) = ShowReport(result.Report);

        var rows = writer.Tables[2];
        var title = rows.Single(r => r.Name == "Title");
        var tenant = rows.Single(r => r.Name == "Tenant");

        Assert.Equal("FAIL", title.State);
        Assert.False(title.Pass);
        Assert.False(string.IsNullOrWhiteSpace(title.Message));

        Assert.Equal("PASS", tenant.State);
        Assert.StartsWith("con***", tenant.Expose);

        Assert.Equal(rows.Select(r => r.Name).OrderBy(n => n).ToList(), rows.Select(r => r.Name).ToList());
    }

    [Fact]
    public async Task ShowReport_UnsetValue_ShowsDefault()
    {
        var result = await ScreeningHarness.RunValidAsync();

        var (_, writer) = ShowReport(result.Report);

        var port = writer.Tables[2].Single(r => r.Name == "Port");
        Assert.Equal("8080 (default)", port.Expose);
    }

    [Fact]
    public async Task ShowReport_SecretColumn()
    {
        var result = await ScreeningHarness.RunValidAsync();

        var (_, writer) = ShowReport(result.Report);

        Assert.All(writer.Tables[3], r => Assert.Equal("Yes", r.Secret));
        Assert.All(writer.Tables[2], r => Assert.Equal("", r.Secret));
    }

    [Fact]
    public void ShowReport_Joke_IncludesTsaLine()
    {
        var service = new TsaCliService(NullLogger<ITsaCliService>.Instance, new RecordingTableWriter(), new TsaConfiguration());

        using var console = new ConsoleCapture();
        service.ShowReport(new ScreeningReport(), new ScreeningOptions() { Quiet = false, Joke = true });

        Assert.Contains("👮 TSA:", console.Output);
        Assert.Contains("Screening Report", console.Output);
    }

    [Fact]
    public void ShowReport_NoJokeFlag_SkipsTsaLine()
    {
        var service = new TsaCliService(NullLogger<ITsaCliService>.Instance, new RecordingTableWriter(), new TsaConfiguration());

        using var console = new ConsoleCapture();
        service.ShowReport(new ScreeningReport(), new ScreeningOptions() { Quiet = false });

        Assert.DoesNotContain("👮 TSA:", console.Output);
        Assert.Contains("Screening Report", console.Output);
    }

    [Fact]
    public void ShowReport_QuietWithJoke_SkipsTsaLine()
    {
        var service = new TsaCliService(NullLogger<ITsaCliService>.Instance, new RecordingTableWriter(), new TsaConfiguration());

        using var console = new ConsoleCapture();
        service.ShowReport(new ScreeningReport(), new ScreeningOptions() { Quiet = true, Joke = true });

        Assert.DoesNotContain("👮 TSA:", console.Output);
    }

    [Fact]
    public void ShowReport_Quiet_SkipsTsaLine()
    {
        var (output, _) = ShowReport(new ScreeningReport());

        Assert.DoesNotContain("👮 TSA:", output);
        Assert.Contains("Screening Report", output);
    }

    [Fact]
    public void TableWriter_WritesHeadersAndValues()
    {
        using var console = new ConsoleCapture();

        new TsaConsoleTableWriter().WriteConfigTable(new List<ReportItem>()
        {
            new() { Name = "Title", Secret = "", Expose = "Quarterly", State = "PASS", Pass = true },
            new() { Name = "Password", Secret = "Yes", Expose = "ab****", State = "FAIL", Pass = false }
        });

        string output = console.Output;
        foreach (var expected in new[] { "Luggage Item", "Secret", "Value", "State", "Title", "Quarterly", "PASS", "Password", "ab****", "FAIL" })
        {
            Assert.Contains(expected, output);
        }
    }

    [Fact]
    public void TableWriter_AllLinesSameWidth_IncludingWrappedMessages()
    {
        using var console = new ConsoleCapture();

        new TsaConsoleTableWriter().WriteConfigTable(new List<ReportItem>()
        {
            new()
            {
                Name = "Title",
                Expose = "x",
                State = "FAIL",
                Message = "The Title field is required and this message is long enough that it has to wrap across lines. " + new string('w', 120)
            }
        });

        var lines = console.Output.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);

        Assert.True(lines.Length > 5);
        Assert.All(lines, l => Assert.Equal(lines[0].Length, l.Length));
        Assert.Contains(lines, l => l.Contains("The Title field is required"));
    }
}
