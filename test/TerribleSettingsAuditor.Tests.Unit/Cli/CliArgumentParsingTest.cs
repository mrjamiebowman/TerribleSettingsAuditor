namespace TerribleSettingsAuditor.Core.Tests.Unit.Cli;

/// <summary>
///  "dotnet run -- tsa ..." argument parsing (Builder.GetTsaArgs / ParseScreeningOptions / TryGetJsonPath).
/// </summary>
public class CliArgumentParsingTest
{
    public static TheoryData<string[]?> NoTsaCommandArgs => new()
    {
        null,
        Array.Empty<string>(),
        new[] { "--screen" },
        new[] { "--urls", "http://localhost:5000" }
    };

    [Theory]
    [MemberData(nameof(NoTsaCommandArgs))]
    public void GetTsaArgs_NoTsaCommand_ReturnsEmpty(string[]? args)
    {
        Assert.Empty(Builder.GetTsaArgs(args));
    }

    [Fact]
    public void GetTsaArgs_IgnoresArgumentsBeforeTsa()
    {
        var result = Builder.GetTsaArgs(new[] { "--environment", "Production", "tsa", "--screen", "--quiet" });

        Assert.Equal(new[] { "--screen", "--quiet" }, result);
    }

    [Fact]
    public void GetTsaArgs_TsaOnly_ReturnsEmpty()
    {
        Assert.Empty(Builder.GetTsaArgs(new[] { "tsa" }));
    }

    [Theory]
    [InlineData("--screen")]
    [InlineData("--SCREEN")]
    [InlineData("-s")]
    public void HasArg_MatchesFlagsCaseInsensitively(string arg)
    {
        Assert.True(Builder.HasArg(new[] { "--quiet", arg }, "--screen", "-s"));
    }

    [Fact]
    public void HasArg_DoesNotMatchPartialFlags()
    {
        Assert.False(Builder.HasArg(new[] { "--screening", "--s" }, "--screen", "-s"));
    }

    [Fact]
    public void ParseScreeningOptions_NoFlags_AllDefaults()
    {
        var options = Builder.ParseScreeningOptions(new[] { "--screen" });

        Assert.False(options.Quiet);
        Assert.False(options.NoAbort);
        Assert.False(options.Joke);
        Assert.False(options.NoJoke);
        Assert.False(options.Json);
        Assert.Null(options.JsonPath);
    }

    [Theory]
    [InlineData("--no-abort")]
    [InlineData("--noabort")]
    public void ParseScreeningOptions_NoAbort(string flag)
    {
        Assert.True(Builder.ParseScreeningOptions(new[] { "--screen", flag }).NoAbort);
    }

    [Theory]
    [InlineData("--no-joke")]
    [InlineData("--nojoke")]
    public void ParseScreeningOptions_NoJoke(string flag)
    {
        Assert.True(Builder.ParseScreeningOptions(new[] { "--screen", flag }).NoJoke);
    }

    [Theory]
    [InlineData("--joke")]
    [InlineData("-j")]
    public void ParseScreeningOptions_Joke(string flag)
    {
        Assert.True(Builder.ParseScreeningOptions(new[] { "--screen", flag }).Joke);
    }

    [Fact]
    public void ParseScreeningOptions_NoJokeWinsOverJoke()
    {
        Assert.False(Builder.ParseScreeningOptions(new[] { "--screen", "--joke", "--no-joke" }).Joke);
    }

    [Fact]
    public void ParseScreeningOptions_Quiet()
    {
        Assert.True(Builder.ParseScreeningOptions(new[] { "--screen", "--quiet" }).Quiet);
    }

    [Fact]
    public void ParseScreeningOptions_FlagOrderDoesNotMatter()
    {
        var a = Builder.ParseScreeningOptions(new[] { "--screen", "--json", "out.json", "--quiet", "--no-abort" });
        var b = Builder.ParseScreeningOptions(new[] { "--no-abort", "--quiet", "--json", "out.json", "--screen" });

        Assert.Equal(a.Quiet, b.Quiet);
        Assert.Equal(a.NoAbort, b.NoAbort);
        Assert.Equal(a.Json, b.Json);
        Assert.Equal(a.JsonPath, b.JsonPath);
        Assert.Equal("out.json", b.JsonPath);
    }

    [Theory]
    // no file: default file
    [InlineData(new[] { "--json" }, Builder.DefaultJsonReportFile)]
    [InlineData(new[] { "--json", "--screen" }, Builder.DefaultJsonReportFile)]
    [InlineData(new[] { "--json=" }, Builder.DefaultJsonReportFile)]
    [InlineData(new[] { "--json", "" }, Builder.DefaultJsonReportFile)]
    // explicit file
    [InlineData(new[] { "--json", "report.json" }, "report.json")]
    [InlineData(new[] { "--json=report.json" }, "report.json")]
    [InlineData(new[] { "--JSON", "reports/out.json" }, "reports/out.json")]
    [InlineData(new[] { "--json", @"reports\out.json", "--screen" }, @"reports\out.json")]
    // "-" means stdout
    [InlineData(new[] { "--json", "-" }, null)]
    [InlineData(new[] { "--json=-" }, null)]
    public void TryGetJsonPath_ResolvesFile(string[] args, string? expectedPath)
    {
        bool found = Builder.TryGetJsonPath(args, out string? path);

        Assert.True(found);
        Assert.Equal(expectedPath, path);
    }

    [Fact]
    public void TryGetJsonPath_NoJsonFlag_ReturnsFalse()
    {
        bool found = Builder.TryGetJsonPath(new[] { "--screen", "report.json" }, out string? path);

        Assert.False(found);
        Assert.Null(path);
    }

    [Fact]
    public void ParseScreeningOptions_JsonToStdout()
    {
        var options = Builder.ParseScreeningOptions(new[] { "--screen", "--json", "-" });

        Assert.True(options.Json);
        Assert.Null(options.JsonPath);
    }
}
