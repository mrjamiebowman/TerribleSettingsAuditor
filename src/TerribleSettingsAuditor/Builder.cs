using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using OpenTelemetry.Metrics;
using TerribleSettingsAuditor.Configuration;
using TerribleSettingsAuditor.Helpers;
using TerribleSettingsAuditor.Interfaces;
using TerribleSettingsAuditor.Models;
using TerribleSettingsAuditor.Services;
using TerribleSettingsAuditor.Validators;

namespace TerribleSettingsAuditor;

public static class Builder
{
    private static TsaConfiguration? TsaConfiguration { get; set; }

    /// <summary>
    ///  Add Terrible Settings Auditor (TSA)
    /// </summary>
    /// <param name="services"></param>
    /// <param name="configuration"></param>
    /// <returns></returns>
    public static TBuilder AddTerribleSettingsAuditor<TBuilder>(this TBuilder builder, Action<TsaConfiguration>? tsaSettings = default) where TBuilder : IHostApplicationBuilder
    {
        // configuration
        TsaConfiguration tsaConfiguration = new TsaConfiguration();
        builder.Configuration.GetSection(TsaConfiguration.Position).Bind(tsaConfiguration);
        TsaConfiguration = tsaConfiguration;

        if (tsaSettings != null)
        {
            tsaSettings.Invoke(tsaConfiguration);
        }

        builder.Services.AddSingleton(tsaConfiguration);

        // services
        builder.Services.TryAddTransient<ITsaCliService, TsaCliService>();
        builder.Services.TryAddTransient<ITSA, TSA>();
        builder.Services.TryAddTransient<ITsaConsoleTableWriter, TsaConsoleTableWriter>();
        builder.Services.TryAddTransient<ITsaConfigValidator, TsaConfigValidator>();

        return builder;
    }

    /// <summary>
    ///  Exports Terrible Settings Auditor (TSA) metrics through OpenTelemetry:
    ///  <c>tsa.screenings</c>, <c>tsa.screening.duration</c>, <c>tsa.settings.total</c> and <c>tsa.settings.failed</c>.
    ///  Only counts are exported, never setting values, so it is safe in every environment.
    ///  <code>
    ///  builder.Services.AddOpenTelemetry()
    ///      .WithMetrics(metrics => metrics.AddTerribleSettingsAuditor());
    ///  </code>
    /// </summary>
    public static MeterProviderBuilder AddTerribleSettingsAuditor(this MeterProviderBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        return builder.AddMeter(OTel.MeterName);
    }

    /// <summary>
    ///  Use Terrible Settings Auditor (TSA)
    /// </summary>
    /// <param name="app"></param>
    /// <param name="args"></param>
    /// <returns></returns>
    public static async Task<IApplicationBuilder> UseTerribleSettingsAuditorAsync(this IApplicationBuilder app, string[]? args = null)
    {
        // tsa configuration
        TsaConfiguration tsaConfiguration = app.ApplicationServices.GetRequiredService<TsaConfiguration>();

        // cts
        CancellationTokenSource cts = new CancellationTokenSource();

        // unicode
        Console.OutputEncoding = System.Text.Encoding.UTF8;

        // cli
        await ProcessCliCommandsAsync(app, args, cts.Token);

        // process config
        await ProcessAsync(app, args, cts.Token);

        return app;
    }

    private static async Task ProcessAsync(IApplicationBuilder app, string[]? args = null, CancellationToken cancellationToken = default)
    {
        // configuration
        TsaConfiguration tsaConfiguration = app.ApplicationServices.GetRequiredService<TsaConfiguration>();

        if (tsaConfiguration.ScreenOnStartup == false)
        {
            return;
        }

        // banner
        TsaCliService.ShowBanner();

        // tsa
        var tsa = app.ApplicationServices.GetRequiredService<ITSA>();
        var tsaCli = app.ApplicationServices.GetRequiredService<ITsaCliService>();

        // tsa: screen
        var assemblies = AppDomain.CurrentDomain.GetAssemblies();

        // screening options
        ScreeningOptions screeningOptions = new ScreeningOptions();
        screeningOptions.Assemblies = assemblies;

        // metrics: startup screening runs before the host starts, so make sure the OpenTelemetry
        // MeterProvider (if the app uses one) is built and listening first, or these measurements are lost.
        app.ApplicationServices.GetService<MeterProvider>();

        // screening report
        var screeningReport = await tsa.ScreenAsync(app.ApplicationServices, screeningOptions, cancellationToken);

        // render report
        tsaCli.ShowReport(screeningReport, screeningOptions);
        
        // cli: ci/cd
        if (screeningReport.Pass == false && tsaConfiguration.AbortOnScreenFailure == true)
        {
            // fail
            Environment.Exit(1);
        }
    }

    /// <summary>
    ///  True if any of the given flags appear in the arguments (case-insensitive).
    /// </summary>
    internal static bool HasArg(string[] args, params string[] flags) =>
        args.Any(arg => flags.Any(flag => arg.Equals(flag, StringComparison.OrdinalIgnoreCase)));

    /// <summary>
    ///  The arguments after "tsa". Empty when "tsa" isn't present.
    ///  tsa flags must come after "tsa", but can be in any order (i.e., "tsa --json --screen" == "tsa --screen --json")
    /// </summary>
    internal static string[] GetTsaArgs(string[]? args)
    {
        if (args == null || !args.Contains("tsa"))
        {
            return Array.Empty<string>();
        }

        return args.SkipWhile(x => x != "tsa").Skip(1).ToArray();
    }

    /// <summary>
    ///  Builds the screening options from the arguments after "tsa".
    /// </summary>
    internal static ScreeningOptions ParseScreeningOptions(string[] tsaArgs)
    {
        // --json [file]  -> file defaults to tsa-report.json; "--json -" writes to stdout
        bool optionJson = TryGetJsonPath(tsaArgs, out string? jsonPath);

        bool noJoke = HasArg(tsaArgs, "--no-joke", "--nojoke");

        return new ScreeningOptions()
        {
            Joke = HasArg(tsaArgs, "--joke", "-j") && noJoke == false,
            NoJoke = noJoke,
            Quiet = HasArg(tsaArgs, "--quiet"),
            NoAbort = HasArg(tsaArgs, "--no-abort", "--noabort"),
            Json = optionJson,
            JsonPath = jsonPath
        };
    }

    public const string DefaultJsonReportFile = "tsa-report.json";

    /// <summary>
    ///  Finds --json and its optional file name: "--json", "--json report.json" or "--json=report.json".
    ///  The next argument is only treated as the file name if it isn't another flag.
    ///  jsonPath is null when the report should go to stdout ("--json -").
    /// </summary>
    internal static bool TryGetJsonPath(string[] args, out string? jsonPath)
    {
        jsonPath = null;

        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];

            if (arg.StartsWith("--json=", StringComparison.OrdinalIgnoreCase))
            {
                string value = arg.Substring("--json=".Length);
                jsonPath = value == "-" ? null : (string.IsNullOrWhiteSpace(value) ? DefaultJsonReportFile : value);
                return true;
            }

            if (arg.Equals("--json", StringComparison.OrdinalIgnoreCase))
            {
                string? next = i + 1 < args.Length ? args[i + 1] : null;

                if (next == "-")
                {
                    jsonPath = null;
                }
                else if (!string.IsNullOrWhiteSpace(next) && !next!.StartsWith("-"))
                {
                    jsonPath = next;
                }
                else
                {
                    jsonPath = DefaultJsonReportFile;
                }

                return true;
            }
        }

        return false;
    }

    private static async Task ProcessCliCommandsAsync(IApplicationBuilder app, string[]? args = null, CancellationToken cancellationToken = default)
    {
        if (
            (args == null || args.Length == 0 || args?.Contains("tsa") == false))
        {
            // if we aren't validating on startup and we don't have a tsa argument then return...
            return;
        }

        // tsa
        var tsa = app.ApplicationServices.GetRequiredService<ITSA>();
        var tsaCli = app.ApplicationServices.GetRequiredService<ITsaCliService>();

        /****************************************/
        /*                params                */
        /****************************************/

        string[] tsaArgs = GetTsaArgs(args);

        ScreeningOptions screeningOptions = ParseScreeningOptions(tsaArgs);

        /****************************************/
        /*             general cli              */
        /****************************************/

        // --quiet / --json - (json on stdout must be the only thing written to stdout)
        bool jsonToStdout = screeningOptions.Json && screeningOptions.JsonPath == null;

        if (screeningOptions.Quiet == false && jsonToStdout == false)
        {
            // banner
            TsaCliService.ShowBanner();
        }

        // help
        if (HasArg(tsaArgs, "--help", "-h"))
        {
            TsaCliService.ShowHelp();
            Environment.Exit(0);
        }

        // tsa: generate config
        if (HasArg(tsaArgs, "--generate-config", "-gc"))
        {
            CLI.WriteLinLineYellow("Generating TSA Config...");
            Environment.Exit(0);
        }

        // tsa: joke (on its own; with --screen the joke is shown in the report instead)
        if (HasArg(tsaArgs, "--joke", "-j") && HasArg(tsaArgs, "--screen", "-s") == false)
        {
            TsaCliService.GenerateJoke();
            Environment.Exit(0);
        }

        /****************************************/
        /*               screening              */
        /****************************************/

        // tsa: screen
        if (HasArg(tsaArgs, "--screen", "-s"))
        {
            screeningOptions.Assemblies = AppDomain.CurrentDomain.GetAssemblies();

            // screening report
            var screeningReport = await tsa.ScreenAsync(app.ApplicationServices, screeningOptions, cancellationToken);

            // render report
            if (jsonToStdout)
            {
                tsaCli.ShowJsonReport(screeningReport);
            }
            else if (screeningOptions.Json)
            {
                try
                {
                    string fullPath = tsaCli.WriteJsonReport(screeningReport, screeningOptions.JsonPath!);
                    CLI.WriteLineGreen($" 📄 TSA report written to {fullPath}");
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
                {
                    CLI.WriteLineError($"TSA: unable to write report to '{screeningOptions.JsonPath}': {ex.Message}");
                    Environment.Exit(1);
                }
            }
            else
            {
                tsaCli.ShowReport(screeningReport, screeningOptions);
            }

            if (screeningOptions.NoAbort)
            {
                // return app or this will stop execution.
                return;
            }

            // will abort (ci/cd)
            if (screeningReport.Pass == true)
            {
                // success
                Environment.Exit(0);
            }
            else
            {
                // fail
                Environment.Exit(1);
            }
        }

        /****************************************/
        /*               validation             */
        /****************************************/

        //// tsa: validate
        //if (args[0] == "tsa" && (args[1] == "--validate" || args[1] == "-v"))
        //{
        //    var assemblies = AppDomain.CurrentDomain.GetAssemblies();
        //    var screeningReport = await tsa.ValidateAsync(app.ApplicationServices, assemblies);
        //    TsaCli.ShowReport(screeningReport);

        //    if (tsaConfiguration.AbortValidationFailure == false || screeningReport.Pass == true)
        //    {
        //        Environment.Exit(0);
        //    }
        //    else
        //    {
        //        Environment.Exit(1);
        //    }
        //}
    }

    public static OptionsBuilder<TOptions> ValidateWithTsa<TOptions>(this OptionsBuilder<TOptions> optionsBuilder) where TOptions : class
    {
        if (optionsBuilder == null) throw new ArgumentNullException(nameof(optionsBuilder));

        optionsBuilder.Services.AddOptions<TsaValidatorOptions>()
            .Configure<IOptionsMonitor<TOptions>>((vo, options) =>
            {
                var tsaRegistration = new TsaValidatorRegistration()
                {
                    Resolver = () => options.Get(optionsBuilder.Name),
                    OptionsType = typeof(TOptions),
                    MonitorType = options.GetType(),
                    Name = optionsBuilder.Name
                };

                vo._validators[(typeof(TOptions), optionsBuilder.Name)] = tsaRegistration;
            });

        return optionsBuilder;
    }
}
