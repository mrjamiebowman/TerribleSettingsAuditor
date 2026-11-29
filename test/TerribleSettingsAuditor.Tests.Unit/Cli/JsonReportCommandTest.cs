using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using TerribleSettingsAuditor.Configuration;
using TerribleSettingsAuditor.Core.Tests.Unit.Infrastructure;
using TerribleSettingsAuditor.Interfaces;
using TerribleSettingsAuditor.Models;
using TerribleSettingsAuditor.Services;

namespace TerribleSettingsAuditor.Core.Tests.Unit.Cli;

/// <summary>
///  tsa --screen --json [file] / --json -: where the report goes.
/// </summary>
[Collection(ConsoleCollection.Name)]
public class JsonReportCommandTest : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "tsa-tests", Guid.NewGuid().ToString("N"));

    private static TsaCliService CreateService() =>
        new(NullLogger<ITsaCliService>.Instance, new TsaConsoleTableWriter(), new TsaConfiguration());

    private static ScreeningReport SampleReport() => new()
    {
        Pass = true,
        Configuration =
        {
            new ConfigurationReport()
            {
                Name = "Sample",
                Namespace = "Tests",
                Passed = true,
                Properties = { new ConfigurationPropertyReport() { Name = "Value", Pass = true } }
            }
        }
    };

    [Fact]
    public void ShowJsonReport_WritesOnlyJsonToStdout()
    {
        using var console = new ConsoleCapture();

        CreateService().ShowJsonReport(SampleReport());

        // stdout must be parseable as-is so it can be piped (tsa --screen --json - | jq)
        using var doc = JsonDocument.Parse(console.Output);
        Assert.Equal("TerribleSettingsAuditor", doc.RootElement.GetProperty("reportName").GetString());
    }

    [Fact]
    public void WriteJsonReport_CreatesMissingDirectories()
    {
        string path = Path.Combine(_root, "a", "b", "report.json");

        string fullPath = CreateService().WriteJsonReport(SampleReport(), path);

        Assert.Equal(Path.GetFullPath(path), fullPath);
        Assert.True(File.Exists(fullPath));
    }

    [Fact]
    public void WriteJsonReport_AcceptsMixedSeparators()
    {
        string path = _root + @"\mixed/sub\report.json";

        string fullPath = CreateService().WriteJsonReport(SampleReport(), path);

        Assert.True(File.Exists(fullPath));
        Assert.EndsWith(Path.Combine("mixed", "sub", "report.json"), fullPath);
    }

    [Fact]
    public void WriteJsonReport_RelativePath_ResolvesAgainstCurrentDirectory()
    {
        string relative = $"tsa-test-{Guid.NewGuid():N}.json";

        string fullPath = CreateService().WriteJsonReport(SampleReport(), relative);

        try
        {
            Assert.Equal(Path.Combine(Directory.GetCurrentDirectory(), relative), fullPath);
            Assert.True(File.Exists(fullPath));
        }
        finally
        {
            File.Delete(fullPath);
        }
    }

    [Fact]
    public void WriteJsonReport_Utf8WithoutBom_ValidJson()
    {
        string fullPath = CreateService().WriteJsonReport(SampleReport(), Path.Combine(_root, "report.json"));

        byte[] bytes = File.ReadAllBytes(fullPath);

        Assert.Equal((byte)'{', bytes[0]);
        using var doc = JsonDocument.Parse(bytes);
        Assert.True(doc.RootElement.GetProperty("pass").GetBoolean());
    }

    [Fact]
    public void WriteJsonReport_OverwritesExistingFile()
    {
        string path = Path.Combine(_root, "report.json");
        Directory.CreateDirectory(_root);
        File.WriteAllText(path, new string('x', 100_000));

        CreateService().WriteJsonReport(SampleReport(), path);

        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        Assert.Equal("TerribleSettingsAuditor", doc.RootElement.GetProperty("reportName").GetString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void WriteJsonReport_NoPath_Throws(string path)
    {
        Assert.Throws<ArgumentException>(() => CreateService().WriteJsonReport(SampleReport(), path));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }
}
