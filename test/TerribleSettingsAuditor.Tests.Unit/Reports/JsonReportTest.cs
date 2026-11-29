using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using TerribleSettingsAuditor.Configuration;
using TerribleSettingsAuditor.Core.Tests.Unit.Infrastructure;
using TerribleSettingsAuditor.Core.Tests.Unit.TestModels;
using TerribleSettingsAuditor.Interfaces;
using TerribleSettingsAuditor.Models;
using TerribleSettingsAuditor.Services;

namespace TerribleSettingsAuditor.Core.Tests.Unit.Reports;

/// <summary>
///  Shape and ordering of the JSON report (tsa --screen --json).
/// </summary>
public class JsonReportTest : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "tsa-tests", Guid.NewGuid().ToString("N"));

    private async Task<JsonDocument> RenderAsync(Dictionary<string, string?>? settings = null)
    {
        var result = await ScreeningHarness.RunAsync(settings ?? TestSettings.Valid());
        return Render(result.Report);
    }

    private JsonDocument Render(ScreeningReport report)
    {
        var service = new TsaCliService(NullLogger<ITsaCliService>.Instance, new TsaConsoleTableWriter(), new TsaConfiguration());
        string path = service.WriteJsonReport(report, Path.Combine(_root, "report.json"));
        return JsonDocument.Parse(File.ReadAllText(path));
    }

    [Fact]
    public async Task Json_StartsWithReportNameAndVersion()
    {
        using var doc = await RenderAsync();

        var names = doc.RootElement.EnumerateObject().Select(p => p.Name).ToList();

        Assert.Equal("reportName", names[0]);
        Assert.Equal("reportVersion", names[1]);
        Assert.Equal("TerribleSettingsAuditor", doc.RootElement.GetProperty("reportName").GetString());
        Assert.Equal(TsaVersion.Current, doc.RootElement.GetProperty("reportVersion").GetString());
    }

    [Fact]
    public async Task Json_PassReflectsScreening()
    {
        var settings = TestSettings.Valid();
        settings.Remove("ReportOptions:Title");

        using var doc = await RenderAsync(settings);

        Assert.False(doc.RootElement.GetProperty("pass").GetBoolean());
    }

    [Fact]
    public async Task Json_SectionsOrdered_PinnedThenOrderThenUnordered()
    {
        using var doc = await RenderAsync();

        var sections = doc.RootElement.GetProperty("configuration").EnumerateArray().ToList();

        Assert.Equal(
            new[] { nameof(PinnedOptions), nameof(FirstOptions), nameof(ReportOptions), nameof(SecretsOptions), nameof(UnorderedOptions) },
            sections.Select(s => s.GetProperty("name").GetString()));

        // "order" is the 1-based position in the report
        Assert.Equal(new[] { 1, 2, 3, 4, 5 }, sections.Select(s => s.GetProperty("order").GetInt32()));
    }

    [Fact]
    public async Task Json_PropertiesSortedByNameAndNumbered()
    {
        using var doc = await RenderAsync();

        var props = doc.RootElement.GetProperty("configuration").EnumerateArray()
            .Single(s => s.GetProperty("name").GetString() == nameof(ReportOptions))
            .GetProperty("properties").EnumerateArray().ToList();

        var names = props.Select(p => p.GetProperty("name").GetString()!).ToList();

        Assert.Equal(names.OrderBy(n => n).ToList(), names);
        Assert.Equal(Enumerable.Range(1, props.Count), props.Select(p => p.GetProperty("order").GetInt32()));
    }

    [Fact]
    public async Task Json_UsesCamelCase_AndOmitsNulls()
    {
        using var doc = await RenderAsync();

        var section = doc.RootElement.GetProperty("configuration")[0];

        Assert.True(section.TryGetProperty("passed", out _));
        Assert.True(section.TryGetProperty("pinned", out _));
        Assert.False(section.TryGetProperty("Passed", out _));

        // Message is null on sections, so it is left out
        Assert.False(section.TryGetProperty("message", out _));

        // never serialized
        Assert.False(section.TryGetProperty("configurationType", out _));
    }

    [Fact]
    public async Task Json_DoesNotEscapeUrls()
    {
        var result = await ScreeningHarness.RunValidAsync();
        var service = new TsaCliService(NullLogger<ITsaCliService>.Instance, new TsaConsoleTableWriter(), new TsaConfiguration());
        string path = service.WriteJsonReport(result.Report, Path.Combine(_root, "report.json"));

        string json = File.ReadAllText(path);

        Assert.Contains("https://example.test/callback?a=1&b=2", json);
        Assert.DoesNotContain("\\u0026", json);
    }

    [Fact]
    public void Json_DoesNotChangeTheSourceReport()
    {
        var report = new ScreeningReport()
        {
            Configuration =
            {
                new ConfigurationReport() { Name = "B", Order = 2 },
                new ConfigurationReport() { Name = "A", Order = 1 }
            }
        };

        using var doc = Render(report);

        Assert.Equal(new[] { "B", "A" }, report.Configuration.Select(c => c.Name));
        Assert.Equal(2, report.Configuration[0].Order);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }
}
