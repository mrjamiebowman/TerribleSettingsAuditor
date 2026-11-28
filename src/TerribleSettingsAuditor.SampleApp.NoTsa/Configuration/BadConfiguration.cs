using System.ComponentModel.DataAnnotations;

namespace TerribleSettingsAuditor.SampleApp.NoTsa.Configuration;

public class BadConfiguration
{
    /// <summary>
    ///  Configuration Key
    /// </summary>
    public const string Position = "Bad";

    /// <summary>
    ///  This should fail.
    /// </summary>
    [Required]
    public bool? Baddie { get; set; }

    [Required]
    public string? FavoriteUrl { get; set; }
}
