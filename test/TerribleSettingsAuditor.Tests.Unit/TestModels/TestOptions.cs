using System.ComponentModel.DataAnnotations;
using TerribleSettingsAuditor.Abstractions;

namespace TerribleSettingsAuditor.Core.Tests.Unit.TestModels;

// Every [Luggage] class in this assembly is picked up by a screening, so each one must pass
// with TestSettings.Valid() and be registered in ScreeningHarness.

[Luggage("Report settings", Order = 2)]
public class ReportOptions
{
    [Required]
    [LuggageItem("Title", Expose = ExposeMethod.Full)]
    public string? Title { get; set; }

    [Range(1, 65535)]
    [LuggageItem("Port", Expose = ExposeMethod.Full)]
    public int Port { get; set; } = 8080;

    [LuggageItem("Callback Url", Expose = ExposeMethod.Full)]
    public string? CallbackUrl { get; set; }

    [LuggageItem("Tenant", Expose = ExposeMethod.Padded, ShowLeft = 3)]
    public string? Tenant { get; set; }

    [LuggageItem("Not exposed")]
    public string? Hidden { get; set; }

    public ReportSmtpOptions? Smtp { get; set; }
}

public class ReportSmtpOptions
{
    [Required]
    [LuggageItem("SMTP Host", Expose = ExposeMethod.Full)]
    public string? Host { get; set; }
}

[Luggage("Pinned settings", Pinned = true, Order = 10)]
public class PinnedOptions
{
    [LuggageItem("Name", Expose = ExposeMethod.Full)]
    public string? Name { get; set; }
}

[Luggage("First settings", Order = 1)]
public class FirstOptions
{
    [LuggageItem("Name", Expose = ExposeMethod.Full)]
    public string? Name { get; set; }
}

[Luggage("Unordered settings")]
public class UnorderedOptions
{
    [LuggageItem("Name", Expose = ExposeMethod.Full)]
    public string? Name { get; set; }
}

[Luggage("Secrets", Order = 3)]
public class SecretsOptions
{
    [LuggageItem("Secret, not exposed", Secret = true)]
    public string? Hidden { get; set; }

    [LuggageItem("Secret that asks for full exposure", Secret = true, Expose = ExposeMethod.Full)]
    public string? AsksForFull { get; set; }

    [LuggageItem("Secret, padded", Secret = true, Expose = ExposeMethod.Padded, ShowLeft = 4, ShowRight = 4)]
    public string? Padded { get; set; }

    [LuggageItem("Secret, padded, no mask requested", Secret = true, Expose = ExposeMethod.Padded)]
    public string? PaddedNoEdges { get; set; }

    [LuggageItem("Secret that asks to show everything", Secret = true, Expose = ExposeMethod.Padded, ShowLeft = 500, ShowRight = 500)]
    public string? Greedy { get; set; }

    [LuggageItem("Secret with an initializer value", Secret = true, Expose = ExposeMethod.Full)]
    public string? WithInitializer { get; set; } = SecretValues.Initializer;

    [RegularExpression("^never-matches$")]
    [LuggageItem("Secret that fails validation", Secret = true, Expose = ExposeMethod.Padded, ShowLeft = 2)]
    public string? Invalid { get; set; }

    public SecretsNestedOptions? Nested { get; set; }
}

public class SecretsNestedOptions
{
    [LuggageItem("Nested password", Secret = true, Expose = ExposeMethod.Full)]
    public string? Password { get; set; }
}
