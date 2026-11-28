using System.ComponentModel.DataAnnotations;

namespace TerribleSettingsAuditor.SampleApp.NoTsa.Configuration;

public class DatabaseConfiguration
{
    /// <summary>
    ///  Configuration Key. (i.e., Database:ConnectionStringSampleApp)
    /// </summary>
    public const string Position = "Database";
    
    [Required]
    public string? ConnectionStringSampleApp { get; set; }
    
    [Required]
    public string? ConnectionStringUsersDb { get; set; }
}
