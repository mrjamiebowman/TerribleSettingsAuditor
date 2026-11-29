using TerribleSettingsAuditor.Configuration;
using TerribleSettingsAuditor.Core.Tests.Unit.Infrastructure;
using TerribleSettingsAuditor.Core.Tests.Unit.TestModels;

namespace TerribleSettingsAuditor.Core.Tests.Unit.Reports;

/// <summary>
///  TSA.ScreenAsync: what ends up in the screening report.
/// </summary>
public class ScreeningReportTest
{
    [Fact]
    public async Task Screen_AllValid_Passes()
    {
        var result = await ScreeningHarness.RunValidAsync();

        Assert.True(result.Report.Pass);
        Assert.All(result.Report.Configuration, c => Assert.True(c.Passed, $"{c.Name} failed"));
    }

    [Fact]
    public async Task Screen_FindsEveryLuggageClass()
    {
        var result = await ScreeningHarness.RunValidAsync();

        var names = result.Report.Configuration.Select(c => c.Name).OrderBy(n => n).ToList();

        Assert.Equal(new[] { nameof(FirstOptions), nameof(PinnedOptions), nameof(ReportOptions), nameof(SecretsOptions), nameof(UnorderedOptions) }, names);
        Assert.All(result.Report.Configuration, c => Assert.Equal(typeof(ReportOptions).Namespace, c.Namespace));
    }

    [Fact]
    public async Task Screen_MissingRequired_FailsSectionAndReport()
    {
        var settings = TestSettings.Valid();
        settings.Remove("ReportOptions:Title");

        var result = await ScreeningHarness.RunAsync(settings);

        var title = result.Property(nameof(ReportOptions), "Title");
        Assert.False(result.Report.Pass);
        Assert.False(result.Section(nameof(ReportOptions)).Passed);
        Assert.False(title.Pass);
        Assert.True(title.Required);
        Assert.Contains("required", title.Message, StringComparison.OrdinalIgnoreCase);

        // other sections are unaffected
        Assert.True(result.Section(nameof(FirstOptions)).Passed);
    }

    [Fact]
    public async Task Screen_RangeViolation_ReportsMessage()
    {
        var settings = TestSettings.Valid();
        settings["ReportOptions:Port"] = "70000";

        var result = await ScreeningHarness.RunAsync(settings);

        var port = result.Property(nameof(ReportOptions), "Port");
        Assert.False(port.Pass);
        Assert.Contains("1", port.Message);
        Assert.Contains("65535", port.Message);
    }

    [Fact]
    public async Task Screen_CopiesLuggageOrderAndPinned()
    {
        var result = await ScreeningHarness.RunValidAsync();

        Assert.True(result.Section(nameof(PinnedOptions)).Pinned);
        Assert.Equal(10, result.Section(nameof(PinnedOptions)).Order);
        Assert.Equal(1, result.Section(nameof(FirstOptions)).Order);
        Assert.False(result.Section(nameof(FirstOptions)).Pinned);
    }

    [Fact]
    public async Task Screen_Full_ExposesValue()
    {
        var result = await ScreeningHarness.RunValidAsync();

        var title = result.Property(nameof(ReportOptions), "Title");
        Assert.True(title.Expose);
        Assert.Equal("Quarterly Report", title.ExposeValue);
        Assert.True(title.BaggageItem);
        Assert.Equal("Title", title.Description);
    }

    [Fact]
    public async Task Screen_Full_TruncatesToMaxFullValueLength()
    {
        var settings = TestSettings.Valid();
        settings["ReportOptions:Title"] = new string('t', 200);

        var result = await ScreeningHarness.RunAsync(settings, new TsaConfiguration() { MaxFullValueLength = 20 });

        var title = result.Property(nameof(ReportOptions), "Title");
        Assert.Equal(20, title.ExposeValue!.Length);
        Assert.EndsWith("...", title.ExposeValue);
    }

    [Fact]
    public async Task Screen_PaddedNonSecret_MasksAfterShowLeft()
    {
        var result = await ScreeningHarness.RunValidAsync();

        var tenant = result.Property(nameof(ReportOptions), "Tenant");
        Assert.True(tenant.Expose);
        Assert.Equal("con" + new string('*', "contoso-tenant".Length - 3), tenant.ExposeValue);
    }

    [Fact]
    public async Task Screen_ExposeNone_DoesNotExposeValue()
    {
        var result = await ScreeningHarness.RunValidAsync();

        var hidden = result.Property(nameof(ReportOptions), "Hidden");
        Assert.False(hidden.Expose);
        Assert.Equal(string.Empty, hidden.ExposeValue);
    }

    [Fact]
    public async Task Screen_UnsetPropertyWithInitializer_ReportsDefault()
    {
        var result = await ScreeningHarness.RunValidAsync();

        var port = result.Property(nameof(ReportOptions), "Port");
        Assert.True(port.UsingDefault);
        Assert.Equal("8080", port.DefaultValue);
    }

    [Fact]
    public async Task Screen_ConfiguredPropertyWithInitializer_NotUsingDefault()
    {
        var settings = TestSettings.Valid();
        settings["ReportOptions:Port"] = "9090";

        var result = await ScreeningHarness.RunAsync(settings);

        var port = result.Property(nameof(ReportOptions), "Port");
        Assert.False(port.UsingDefault);
        Assert.Equal("8080", port.DefaultValue);
        Assert.Equal("9090", port.ExposeValue);
    }

    [Fact]
    public async Task Screen_NestedSection_UsesParentPrefix()
    {
        var result = await ScreeningHarness.RunValidAsync();

        var section = result.Section(nameof(ReportOptions));
        Assert.Contains(section.Properties, p => p.Name == "Smtp:Host" && p.ExposeValue == "smtp.example.test");
        Assert.DoesNotContain(section.Properties, p => p.Name == "Smtp");
    }

    [Fact]
    public async Task Screen_MissingOptionalNestedSection_IsLeftOff()
    {
        var settings = TestSettings.Valid();
        settings.Remove("ReportOptions:Smtp:Host");

        var result = await ScreeningHarness.RunAsync(settings);

        var section = result.Section(nameof(ReportOptions));
        Assert.True(section.Passed);
        Assert.DoesNotContain(section.Properties, p => p.Name!.StartsWith("Smtp"));
    }
}
