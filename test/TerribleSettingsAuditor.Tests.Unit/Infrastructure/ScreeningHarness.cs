using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using TerribleSettingsAuditor.Configuration;
using TerribleSettingsAuditor.Core.Tests.Unit.TestModels;
using TerribleSettingsAuditor.Models;
using TerribleSettingsAuditor.Validators;

namespace TerribleSettingsAuditor.Core.Tests.Unit.Infrastructure;

/// <summary>
///  Runs a real TSA screening against the [Luggage] classes in this test assembly,
///  bound from an in-memory configuration (section name == class name).
/// </summary>
public static class ScreeningHarness
{
    public static async Task<ScreeningResult> RunAsync(IDictionary<string, string?> settings, TsaConfiguration? tsaConfiguration = null)
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(settings)
            .Build();

        var services = new ServiceCollection();
        services.AddOptions();
        services.Configure<ReportOptions>(configuration.GetSection(nameof(ReportOptions)));
        services.Configure<PinnedOptions>(configuration.GetSection(nameof(PinnedOptions)));
        services.Configure<FirstOptions>(configuration.GetSection(nameof(FirstOptions)));
        services.Configure<UnorderedOptions>(configuration.GetSection(nameof(UnorderedOptions)));
        services.Configure<SecretsOptions>(configuration.GetSection(nameof(SecretsOptions)));

        await using var provider = services.BuildServiceProvider();

        var logger = new ListLogger<TSA>();
        var validator = new TsaConfigValidator(Options.Create(new TsaValidatorOptions()));
        var tsa = new TSA(logger, validator, tsaConfiguration ?? new TsaConfiguration());

        var screeningOptions = new ScreeningOptions()
        {
            Assemblies = new[] { typeof(ScreeningHarness).Assembly }
        };

        var report = await tsa.ScreenAsync(provider, screeningOptions);

        return new ScreeningResult(report, logger);
    }

    public static Task<ScreeningResult> RunValidAsync(TsaConfiguration? tsaConfiguration = null) =>
        RunAsync(TestSettings.Valid(), tsaConfiguration);
}

public sealed record ScreeningResult(ScreeningReport Report, ListLogger<TSA> Logger)
{
    public ConfigurationReport Section(string name) =>
        Report.Configuration.Single(c => c.Name == name);

    public ConfigurationPropertyReport Property(string section, string property) =>
        Section(section).Properties.Single(p => p.Name == property);
}
