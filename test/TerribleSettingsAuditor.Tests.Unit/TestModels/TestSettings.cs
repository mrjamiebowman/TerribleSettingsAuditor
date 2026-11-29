namespace TerribleSettingsAuditor.Core.Tests.Unit.TestModels;

public static class TestSettings
{
    /// <summary>
    ///  Settings that make every test [Luggage] class pass. Tests copy and change these.
    /// </summary>
    public static Dictionary<string, string?> Valid() => new()
    {
        ["ReportOptions:Title"] = "Quarterly Report",
        ["ReportOptions:CallbackUrl"] = "https://example.test/callback?a=1&b=2",
        ["ReportOptions:Tenant"] = "contoso-tenant",
        ["ReportOptions:Hidden"] = "hidden-but-not-secret",
        ["ReportOptions:Smtp:Host"] = "smtp.example.test",

        ["PinnedOptions:Name"] = "pinned",
        ["FirstOptions:Name"] = "first",
        ["UnorderedOptions:Name"] = "unordered",

        ["SecretsOptions:Hidden"] = SecretValues.For("Hidden"),
        ["SecretsOptions:AsksForFull"] = SecretValues.For("AsksForFull"),
        ["SecretsOptions:Padded"] = SecretValues.For("Padded"),
        ["SecretsOptions:PaddedNoEdges"] = SecretValues.For("PaddedNoEdges"),
        ["SecretsOptions:Greedy"] = SecretValues.For("Greedy"),
        ["SecretsOptions:Nested:Password"] = SecretValues.For("Nested"),
    };
}

/// <summary>
///  Secret values used in tests. Each one carries <see cref="Canary"/> in the middle, so a leak of the
///  hidden part of any secret shows up as the canary appearing in output.
/// </summary>
public static class SecretValues
{
    public const string Canary = "LEAKCANARY";

    // long enough that a masked value capped at 30 characters can never reach the canary from either side
    private static readonly string Left = new('A', 33);
    private static readonly string Right = new('Z', 30);

    public static string For(string name) => $"{Left}-{Canary}-{name}-{Right}";

    public static readonly string Initializer = For("Initializer");

    public static readonly string Invalid = For("Invalid");
}
