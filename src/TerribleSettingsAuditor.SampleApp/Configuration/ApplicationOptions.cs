using System.ComponentModel.DataAnnotations;
using TerribleSettingsAuditor.Abstractions;

namespace TerribleSettingsAuditor.SampleApp.Configuration;

[Luggage("Application settings", Pinned = true, Order = 1)]
public class ApplicationOptions
{
    /// <summary>
    ///  Configuration Key. (i.e., Application:DebugMode)
    /// </summary>
    public const string Position = "Application";

    public bool DebugMode { get; set; } = false;

    [Required]
    [LuggageItem("Application Title", Expose = ExposeMethod.Full)]
    public string? Title { get; set; }

    /// <summary>
    ///  DoesntNeedToBeSet - non-nullable should default to 'False'
    /// </summary>
    [LuggageItem("Doesn't need to be set.", Expose = ExposeMethod.Full)]
    public bool DoesntNeedToBeSet { get; set; }

    [LuggageItem("Default Value", Expose = ExposeMethod.Full)]
    public bool? DefaultValue { get; set; } = true;
}
