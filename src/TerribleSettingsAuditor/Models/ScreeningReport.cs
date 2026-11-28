using System.Text.Json.Serialization;

namespace TerribleSettingsAuditor.Models;

#nullable enable

public class ScreeningReport
{
    [JsonPropertyOrder(-2)]
    public string ReportName { get; set; } = "TerribleSettingsAuditor";

    /// <summary>
    ///  Version of the TSA library that produced this report.
    /// </summary>
    [JsonPropertyOrder(-1)]
    public string ReportVersion { get; set; } = TsaVersion.Current;

    public bool Pass { get; set; }

    public List<ConfigurationReport> Configuration = new();
}

public class ConfigurationReport
{
    public bool Passed { get; set; }

    public bool Pinned { get; set; }

    public int? Order { get; set; }

    public string? Name { get; set; }

    public string? Namespace { get; set; }

    [JsonIgnore]
    public Type? ConfigurationType { get; set; }

    public string? Message { get; set; }

    public List<ConfigurationPropertyReport> Properties = new();
}

public class ConfigurationPropertyReport
{
    public bool BaggageItem { get; set; }

    public string? Name { get; set; }

    public string? Description { get; set; }

    public bool Pass { get; set; }

    public string? Message { get; set; }

    public bool? Required { get; set; }

    public int? Order { get; set; } = int.MaxValue;
    
    public bool? Secret { get; set; }

    public bool? Expose { get; set; }

    public string? ExposeValue { get; set; }

    /// <summary>
    ///  The default value for this setting, if one is known. Never populated for secrets.
    /// </summary>
    public string? DefaultValue { get; set; }

    /// <summary>
    ///  True when the setting has no value and the default is being reported instead.
    /// </summary>
    public bool UsingDefault { get; set; }

    public string? Reason { get; set; }
}

#nullable disable