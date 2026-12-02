using System.Reflection;

namespace TerribleSettingsAuditor.Models;

#nullable enable

public class ScreeningOptions
{
    public bool ValidateConfiguration = true;

    /// <summary>
    ///  Show a TSA joke at the top of the screening report (tsa --screen --joke). Off by default.
    /// </summary>
    public bool Joke { get; set; }

    /// <summary>
    ///  Never show a joke, even with --joke (tsa --no-joke). Kept so existing pipelines that pass it still work.
    /// </summary>
    public bool NoJoke { get; set; }

    public bool Quiet { get; set; }

    public bool NoAbort { get; set; }

    /// <summary>
    ///  Output the screening report as JSON instead of the console tables (tsa --screen --json).
    /// </summary>
    public bool Json { get; set; }

    /// <summary>
    ///  File to write the JSON report to (relative to the current directory, or absolute). Null writes to stdout.
    /// </summary>
    public string? JsonPath { get; set; }

    public Assembly[] Assemblies { get; set; }
}

#nullable disable