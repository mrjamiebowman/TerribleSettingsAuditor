using System.ComponentModel.DataAnnotations;
using TerribleSettingsAuditor.Abstractions;

namespace TerribleSettingsAuditor.SampleApp.Configuration;

/// <summary>
///  Example of a configuration class with a sub-class (nested section).
///  appsettings: Email:FromAddress, Email:Smtp:Host, Email:Smtp:Port, ...
/// </summary>
[Luggage("Email settings")]
public class EmailConfiguration
{
    /// <summary>
    ///  Configuration Key. (i.e., Email:Smtp:Host)
    /// </summary>
    public const string Position = "Email";

    [Required]
    [EmailAddress]
    [LuggageItem("From Address", Expose = ExposeMethod.Full)]
    public string? FromAddress { get; set; }

    [Required]
    [LuggageItem("SMTP Server")]
    public SmtpSettings? Smtp { get; set; }
}

/// <summary>
///  Sub-class of <see cref="EmailConfiguration"/>. Bound from the "Email:Smtp" section.
///  Not marked [Luggage]; it's audited through its parent.
/// </summary>
public class SmtpSettings
{
    [Required]
    [LuggageItem("SMTP Host", Expose = ExposeMethod.Full)]
    public string? Host { get; set; }

    [Range(1, 65535)]
    [LuggageItem("SMTP Port", Expose = ExposeMethod.Full)]
    public int Port { get; set; } = 587;

    [LuggageItem("Use SSL", Expose = ExposeMethod.Full)]
    public bool EnableSsl { get; set; } = true;

    [Required]
    [LuggageItem("SMTP Username", Expose = ExposeMethod.Full)]
    public string? Username { get; set; }

    [Required]
    [LuggageItem("SMTP Password", Secret = true, Expose = ExposeMethod.Padded, ShowLeft = 2)]
    public string? Password { get; set; }
}
