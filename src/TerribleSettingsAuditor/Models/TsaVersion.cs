using System.Reflection;

namespace TerribleSettingsAuditor.Models;

public static class TsaVersion
{
    /// <summary>
    ///  The TSA library version, from AssemblyInformationalVersion (set by -p:Version=...),
    ///  without the "+commit" source-link suffix.
    /// </summary>
    public static string Current { get; } = GetVersion();

    private static string GetVersion()
    {
        var assembly = typeof(TsaVersion).Assembly;

        string? version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                          ?? assembly.GetName().Version?.ToString();

        if (string.IsNullOrWhiteSpace(version))
        {
            return "unknown";
        }

        int plus = version!.IndexOf('+');

        return plus >= 0 ? version.Substring(0, plus) : version;
    }
}
