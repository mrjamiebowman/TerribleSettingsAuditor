using TerribleSettingsAuditor.Core.Tests.Unit.Infrastructure;
using TerribleSettingsAuditor.Helpers;
using TerribleSettingsAuditor.Services;

namespace TerribleSettingsAuditor.Core.Tests.Unit.Cli;

/// <summary>
///  Output of the CLI commands: tsa --help, tsa --joke, banner and blocks.
/// </summary>
[Collection(ConsoleCollection.Name)]
public class CliCommandOutputTest
{
    [Theory]
    [InlineData("tsa --help")]
    [InlineData("tsa --screen")]
    [InlineData("tsa --screen --json")]
    [InlineData("tsa --joke")]
    public void ShowHelp_ListsCommand(string command)
    {
        using var console = new ConsoleCapture();

        TsaCliService.ShowHelp();

        Assert.Contains(command, console.Output);
    }

    [Fact]
    public void ShowBanner_IncludesDisclaimerAndRepository()
    {
        using var console = new ConsoleCapture();

        TsaCliService.ShowBanner();

        Assert.Contains("Terrible Settings Auditor (TSA)", console.Output);
        Assert.Contains("not affiliated with or endorsed by the Transportation Security Administration", console.Output);
        Assert.Contains("https://github.com/mrjamiebowman/TerribleSettingsAuditor", console.Output);
    }

    [Fact]
    public void GenerateJoke_WritesTsaLine()
    {
        using var console = new ConsoleCapture();

        TsaCliService.GenerateJoke();

        Assert.Contains("👮 TSA: ", console.Output);
    }

    [Fact]
    public void GenerateRandomScreeningReportMessage_ReturnsText()
    {
        for (int i = 0; i < 25; i++)
        {
            Assert.False(string.IsNullOrWhiteSpace(CLI.GenerateRandomScreeningReportMessage()));
        }
    }

    [Fact]
    public void ShowBlock_WritesTitleBetweenBorders()
    {
        using var console = new ConsoleCapture();

        TsaCliService.ShowBlock("Title", "Body text", 20);

        var lines = console.Output.Split(Environment.NewLine);

        Assert.Equal(new string('*', 20), lines[0]);
        Assert.Equal("Title", lines[1].Trim());
        Assert.Equal(new string('*', 20), lines[2]);
        Assert.Contains("Body text", console.Output);
    }

    [Fact]
    public void ShowBlock_NoMessage_WritesOnlyBlock()
    {
        using var console = new ConsoleCapture();

        TsaCliService.ShowBlock("Title", null, 20);

        var lines = console.Output.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal(3, lines.Length);
    }

    [Fact]
    public void CenterText_PadsToCenter()
    {
        Assert.Equal("    abc", TsaCliService.CenterText("  abc  ", 11));
    }

    [Fact]
    public void CenterText_TooLong_Truncates()
    {
        var result = TsaCliService.CenterText(new string('x', 20), 10);

        Assert.Equal(" xxxxxx..", result);
    }
}
