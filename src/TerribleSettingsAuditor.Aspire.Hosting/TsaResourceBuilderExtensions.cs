using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Aspire.Hosting.ApplicationModel;

namespace Aspire.Hosting;

/// <summary>
///  .NET Aspire integration for Terrible Settings Auditor (TSA).
/// </summary>
public static class TsaResourceBuilderExtensions
{
    // must match TerribleSettingsAuditor.TsaEndpoints
    private const string ReportKeyEnvironmentVariable = "TSA__ReportKey";
    private const string ReportKeyHeader = "X-TSA-Report-Key";
    private const string DefaultReportPath = "/_tsa/report";

    /// <summary>
    ///  DANGER: LOCAL DEVELOPMENT ONLY. The app side (<c>app.MapTsaReport()</c>) exposes configuration over HTTP;
    ///  it must never run in production. Always wrap that call in <c>#if DEBUG</c>.
    ///  <para>
    ///   Adds a "TSA Report" command to the resource in the Aspire dashboard. Clicking it screens the
    ///   running app's settings and shows the report in a dialog.
    ///  </para>
    ///  <para>
    ///   The app must call <c>app.MapTsaReport()</c>. A new 256-bit random key is generated on every run, passed to
    ///   the app as the <c>TSA__ReportKey</c> environment variable and sent by the dashboard command; only requests
    ///   carrying that key get the report. The key lives in memory for that run only. Nothing is added when
    ///   publishing/deploying, so the endpoint never exists outside a local Aspire run.
    ///  </para>
    /// </summary>
    public static IResourceBuilder<T> WithTsaReport<T>(this IResourceBuilder<T> builder, string reportPath = DefaultReportPath)
        where T : IResourceWithEndpoints, IResourceWithEnvironment
    {
        // run mode only: never put the key into a publish/deploy manifest
        if (builder.ApplicationBuilder.ExecutionContext.IsRunMode == false)
        {
            return builder;
        }

        string reportKey = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

        builder.WithEnvironment(ReportKeyEnvironmentVariable, reportKey);

        builder.WithCommand(
            name: "tsa-report",
            displayName: "TSA Report",
            executeCommand: context => ExecuteAsync(builder.Resource, reportPath, reportKey, context),
            commandOptions: new CommandOptions()
            {
                Description = "Screen this app's settings with Terrible Settings Auditor.",
                IconName = "ShieldCheckmark",
                IconVariant = IconVariant.Regular,
                IsHighlighted = true,
                UpdateState = context => context.ResourceSnapshot.State?.Text == KnownResourceStates.Running
                    ? ResourceCommandState.Enabled
                    : ResourceCommandState.Disabled
            });

        return builder;
    }

    private static async Task<ExecuteCommandResult> ExecuteAsync(IResourceWithEndpoints resource, string reportPath, string reportKey, ExecuteCommandContext context)
    {
        // prefer https (the app may redirect http -> https), fall back to http
        var endpoints = resource.GetEndpoints().Where(e => e.IsAllocated).ToList();
        var endpoint = endpoints.FirstOrDefault(e => e.EndpointName == "https")
                       ?? endpoints.FirstOrDefault(e => e.EndpointName == "http")
                       ?? endpoints.FirstOrDefault();

        if (endpoint == null)
        {
            return CommandResults.Failure("TSA: the resource has no allocated HTTP endpoint.");
        }

        var url = new Uri(new Uri(endpoint.Url), reportPath);

        try
        {
            using var http = new HttpClient() { Timeout = TimeSpan.FromSeconds(30) };
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Add(ReportKeyHeader, reportKey);

            using var response = await http.SendAsync(request, context.CancellationToken);

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return CommandResults.Failure("TSA: report endpoint not found. Call app.MapTsaReport() in the app (Development only).");
            }

            response.EnsureSuccessStatusCode();

            string json = await response.Content.ReadAsStringAsync(context.CancellationToken);

            var (markdown, pass, failed, total) = BuildMarkdown(json, context.ResourceName);

            string message = pass
                ? $"TSA: all {total} settings passed"
                : $"TSA: {failed} of {total} settings failed";

            // success = the command ran; the report itself says whether the settings passed
            return CommandResults.Success(message, markdown, CommandResultFormat.Markdown, displayImmediately: true);
        }
        catch (Exception ex) when (ex is HttpRequestException || ex is TaskCanceledException || ex is JsonException)
        {
            return CommandResults.Failure($"TSA: unable to get the report from {url}: {ex.Message}");
        }
    }

    private static (string Markdown, bool Pass, int Failed, int Total) BuildMarkdown(string json, string resourceName)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        bool pass = root.GetProperty("pass").GetBoolean();
        string reportName = GetString(root, "reportName") ?? "TerribleSettingsAuditor";
        string reportVersion = GetString(root, "reportVersion") ?? "";

        var sections = root.TryGetProperty("configuration", out var configuration) && configuration.ValueKind == JsonValueKind.Array
            ? configuration.EnumerateArray().ToList()
            : new List<JsonElement>();

        var properties = sections
            .SelectMany(s => s.TryGetProperty("properties", out var p) ? p.EnumerateArray() : Enumerable.Empty<JsonElement>())
            .ToList();

        int total = properties.Count;
        int failed = properties.Count(p => p.TryGetProperty("pass", out var v) && v.ValueKind == JsonValueKind.False);

        var md = new StringBuilder();

        md.AppendLine(pass
            ? $"## ✅ PASS: all {total} settings passed"
            : $"## ❌ FAIL: {failed} of {total} settings failed");
        md.AppendLine();
        md.AppendLine($"**{reportName}** {reportVersion} · resource `{resourceName}` · {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        md.AppendLine();

        foreach (var section in sections)
        {
            bool sectionPassed = section.TryGetProperty("passed", out var sp) && sp.ValueKind == JsonValueKind.True;

            md.AppendLine($"### {(sectionPassed ? "✅" : "❌")} {Escape(GetString(section, "name"))}");
            md.AppendLine();
            md.AppendLine("| | Setting | Value | Notes |");
            md.AppendLine("|---|---|---|---|");

            if (section.TryGetProperty("properties", out var sectionProperties))
            {
                foreach (var property in sectionProperties.EnumerateArray())
                {
                    bool propertyPassed = property.TryGetProperty("pass", out var pp) && pp.ValueKind == JsonValueKind.True;
                    bool secret = property.TryGetProperty("secret", out var s) && s.ValueKind == JsonValueKind.True;
                    bool required = property.TryGetProperty("required", out var r) && r.ValueKind == JsonValueKind.True;
                    bool expose = property.TryGetProperty("expose", out var e) && e.ValueKind == JsonValueKind.True;
                    bool usingDefault = property.TryGetProperty("usingDefault", out var d) && d.ValueKind == JsonValueKind.True;

                    string value = usingDefault
                        ? $"`{Escape(GetString(property, "defaultValue"))}` *(default)*"
                        : expose && !string.IsNullOrEmpty(GetString(property, "exposeValue"))
                            ? $"`{Escape(GetString(property, "exposeValue"))}`"
                            : "";

                    var notes = new List<string>();
                    if (secret) notes.Add("🔒 secret");
                    if (required) notes.Add("required");
                    string? message = GetString(property, "message");
                    if (!string.IsNullOrWhiteSpace(message)) notes.Add($"**{Escape(message)}**");

                    md.AppendLine($"| {(propertyPassed ? "✅" : "❌")} | {Escape(GetString(property, "name"))} | {value} | {string.Join(" · ", notes)} |");
                }
            }

            md.AppendLine();
        }

        return (md.ToString(), pass, failed, total);
    }

    private static string? GetString(JsonElement element, string name)
        => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    // keep table cells intact
    private static string Escape(string? value)
        => (value ?? "").Replace("|", "\\|").Replace("`", "'").Replace("\r", " ").Replace("\n", " ");
}
