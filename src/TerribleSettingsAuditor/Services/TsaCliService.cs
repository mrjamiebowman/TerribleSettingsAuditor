using Microsoft.Extensions.Logging;
using System.Text.Encodings.Web;
using System.Text.Json;
using TerribleSettingsAuditor.Configuration;
using TerribleSettingsAuditor.Helpers;
using TerribleSettingsAuditor.Interfaces;
using TerribleSettingsAuditor.Models;

namespace TerribleSettingsAuditor.Services;

public class TsaCliService : ITsaCliService 
{
    // logger
    private readonly ILogger<ITsaCliService> _logger;

    // services
    private readonly ITsaConsoleTableWriter _consoleTableWriter;

    // configuration
    private readonly TsaConfiguration _tsaConfiguration;

    public TsaCliService(ILogger<ITsaCliService> logger, ITsaConsoleTableWriter consoleTableWriter, TsaConfiguration tsaConfiguration)
    {
        _logger = logger;
        _consoleTableWriter = consoleTableWriter;
        _tsaConfiguration = tsaConfiguration;
    }

    public void ShowReport(ScreeningReport screeningReport, ScreeningOptions? screeningOptions)
    {
        Console.WriteLine("");
        if (screeningOptions?.Quiet == false && screeningOptions.Joke)
        {
            Console.WriteLine("");
            CLI.WriteLineGreen($" 👮 TSA: {CLI.GenerateRandomScreeningReportMessage()}");
            Console.WriteLine("");
        }
        ShowBlock(" 📄 Screening Report");
        Console.WriteLine("");

        // sort & order: pinned first, then by Order (lowest first); no Order sorts last.
        var reports = screeningReport.Configuration.OrderByDescending(x => x.Pinned)
                                                   .ThenBy(x => x.Order ?? int.MaxValue).ToList();

        foreach (var item in reports)
        {
            CLI.WriteLinLineYellow($"{CLI.Icons.Luggage} Luggage: {item.Name}, ({item.Namespace})");

            List<ReportItem> reportItems = new List<ReportItem>();

            foreach (var prop in item.Properties.OrderBy(x => x.Name))
            {
                // vars
                var icon = prop.Pass ? CLI.Icons.Success : CLI.Icons.Failure;
                var required = (prop.Required ?? false) ? "Yes" : "";

                // Luggage Item (✅ / ❌)
                var reportItem = new ReportItem();
                reportItem.Name = prop.Name;
                reportItem.Description = prop.Description;
                reportItem.Message = prop.Message;
                reportItem.Icon = icon;
                reportItem.Description = prop.Description;
                reportItem.Secret = (prop.Secret ?? false) ? "Yes" : "";
                reportItem.State = (prop.Pass ? "PASS" : "FAIL");
                reportItem.Pass = prop.Pass;

                // expose
                if (prop.Expose == true)
                {
                    reportItem.Expose = prop.ExposeValue;
                }

                // no value configured: show the default instead
                if (prop.UsingDefault)
                {
                    reportItem.Expose = $"{prop.DefaultValue} (default)";
                }

                reportItems.Add(reportItem);
            }

            // output config table
            _consoleTableWriter.WriteConfigTable(reportItems);

            Console.WriteLine("");
        }
    }

    private static readonly JsonSerializerOptions JsonReportOptions = new()
    {
        WriteIndented = true,
        IncludeFields = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,

        // keep connection strings / urls readable (no & etc). output is stdout, not html.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>
    ///  Writes the screening report to stdout as JSON (tsa --screen --json). Same ordering as the console report.
    /// </summary>
    public void ShowJsonReport(ScreeningReport screeningReport)
    {
        Console.WriteLine(ToJson(screeningReport));
    }

    /// <summary>
    ///  Writes the JSON report to <paramref name="path"/> and returns the full path.
    ///  Relative paths resolve against the current directory. Both / and \ work as separators on Windows and Linux.
    ///  Missing directories are created.
    /// </summary>
    public string WriteJsonReport(ScreeningReport screeningReport, string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException("A file path is required.", nameof(path));
        }

        // normalize separators so "reports\tsa.json" also works on Linux
        string normalized = path.Trim()
            .Replace('\\', Path.DirectorySeparatorChar)
            .Replace('/', Path.DirectorySeparatorChar);

        string fullPath = Path.GetFullPath(normalized);

        string? directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        // utf-8 without BOM
        File.WriteAllText(fullPath, ToJson(screeningReport), new System.Text.UTF8Encoding(false));

        return fullPath;
    }

    private static string ToJson(ScreeningReport screeningReport)
    {
        var report = new ScreeningReport()
        {
            ReportName = screeningReport.ReportName,
            ReportVersion = screeningReport.ReportVersion,
            Pass = screeningReport.Pass,
            Configuration = screeningReport.Configuration
                .OrderByDescending(x => x.Pinned)
                .ThenBy(x => x.Order ?? int.MaxValue)
                // "order" is the position in the report, starting at 1
                .Select((c, i) => new ConfigurationReport()
                {
                    Passed = c.Passed,
                    Pinned = c.Pinned,
                    Order = i + 1,
                    Name = c.Name,
                    Namespace = c.Namespace,
                    Message = c.Message,
                    Properties = c.Properties
                        .OrderBy(p => p.Name)
                        .Select((p, j) => new ConfigurationPropertyReport()
                        {
                            BaggageItem = p.BaggageItem,
                            Name = p.Name,
                            Description = p.Description,
                            Pass = p.Pass,
                            Message = p.Message,
                            Required = p.Required,
                            Order = j + 1,
                            Secret = p.Secret,
                            Expose = p.Expose,
                            ExposeValue = p.ExposeValue,
                            DefaultValue = p.DefaultValue,
                            UsingDefault = p.UsingDefault,
                            Reason = p.Reason
                        })
                        .ToList()
                })
                .ToList()
        };

        return JsonSerializer.Serialize(report, JsonReportOptions);
    }

    public static void ShowLogo()
    {
        CLI.WriteLineGreen(@"");
        CLI.WriteLineGreen(@"              ______");
        CLI.WriteLineGreen(@"             _\  _~-\___");
        CLI.WriteLineGreen(@"    =  = == (____    ___D");
        CLI.WriteLineGreen(@"                \_____\___________________,-~~~~~~~`-.._");
        CLI.WriteLineGreen(@"                / o O o o o o O O o o o o o o O o       |\_");
        CLI.WriteLineGreen(@"                `~-.__        ___..----..                  )");
        CLI.WriteLineGreen(@"                      `---~~\___________ / ------------`````");
        CLI.WriteLineGreen(@"                      =  === (_________D");
        CLI.WriteLineGreen(@"");
    }

    public static void ShowBanner()
    {
        Console.WriteLine("");
        CLI.WriteLineGreen("✈️ Terrible Settings Auditor (TSA)");
        CLI.WriteLineGreen(@"");
        CLI.WriteLineGreen("Terrible Settings Auditor is an independent developer tool and is not affiliated with or endorsed by the Transportation Security Administration.");
        ShowLogo();
        CLI.WriteLinLineYellow("https://github.com/mrjamiebowman/TerribleSettingsAuditor");
        Console.WriteLine("");
    }

    public static void GenerateJoke()
    {
        CLI.WriteLineGreen(@"");
        CLI.WriteLineGreen($"👮 TSA: {CLI.GenerateRandomScreeningReportMessage()}");
        CLI.WriteLineGreen(@"");
    }

    public static void ShowHelp()
    {
        Console.WriteLine("👮 Terrible Settings Auditor (TSA)");
        Console.WriteLine("tsa --help                Show help info");
        Console.WriteLine("tsa --screen              Ensures all configuration and settings are present.");
        Console.WriteLine("tsa --screen --json [file] Writes the screening report as JSON (default: tsa-report.json, \"-\" for stdout).");
        //Console.WriteLine("tsa --generate          Creates a scaffolded tsa.json configuration file for TSA settings.");
        Console.WriteLine("tsa --screen --joke       Adds a joke to the top of the screening report.");
        Console.WriteLine("tsa --joke                On the house — courtesy of your flight.");
    }

    public static string CenterText(string text, int width)
    {
        text = text.Trim();

        if (text.Length >= width - 2)
        {
            text = text.Substring(0, width - 4) + "..";
        }

        int padding = (width - text.Length) / 2;

        return new string(' ', padding) + text;
    }

    public static void ShowBlock(string title, string? message = null, int x = 60)
    {
        var strBlock = new string('*', x);

        CLI.WriteLineGreen(strBlock);
        CLI.WriteLineGreen(CenterText(title, x));
        CLI.WriteLineGreen(strBlock);

        if (!String.IsNullOrWhiteSpace(message))
        {
            Console.WriteLine("");
            CLI.WriteLineGreen(message);
            Console.WriteLine("");
        }
    }
}
