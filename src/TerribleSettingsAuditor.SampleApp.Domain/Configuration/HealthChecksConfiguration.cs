using System.ComponentModel.DataAnnotations;
using TerribleSettingsAuditor.Abstractions;
using TerribleSettingsAuditor.SampleApp.Domain.Validation;

namespace TerribleSettingsAuditor.SampleApp.Domain.Configuration;

[Luggage("Health Checks")]
public class HealthChecksConfiguration
{
    /// <summary>
    ///  Configuration Key. (i.e., HealthChecks:Urls:0)
    /// </summary>
    public const string Position = "HealthChecks";

    /// <summary>
    ///  URLs to health check. Each entry must be an absolute http/https URL.
    /// </summary>
    [Required]
    [MinLength(1)]
    [UrlList]
    [LuggageItem("Health Check URLs")]
    public List<string>? Urls { get; set; }
}
