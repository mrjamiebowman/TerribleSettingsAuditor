# Terrible Settings Auditor (TSA): .NET Aspire integration

Adds a **TSA Report** button to the .NET Aspire dashboard. Clicking it screens the running app's settings and shows the report in a dialog.

## 🚨 Local development only

The app side of this feature (`app.MapTsaReport()` from the `TerribleSettingsAuditor` package) **exposes your application's configuration over HTTP**: setting names, values marked `Expose = Full` in plain text, and the visible part of masked secrets. **It must never run in production.**

Six independent gates must all pass, or the route doesn't exist / returns `404`:

1. `app.MapTsaReport()` is wrapped in `#if DEBUG`, so Release builds never reference it.
2. The app's entry assembly is a Debug build.
3. The environment is Development (no override).
4. A random key from the AppHost is present, read **only** from the `TSA__ReportKey` environment variable, at least 32 characters.
5. The request comes from the same machine (loopback) with no proxy forwarding headers.
6. The request sends that key in the `X-TSA-Report-Key` header.

## How the key stays in sync

`WithTsaReport()` generates a new 256-bit random key on every `aspire run`, injects it into the app as `TSA__ReportKey`, and the dashboard button sends it back. The key only exists in memory for that run, is never written to disk, and is never added when publishing or deploying.

## Usage

AppHost:

```csharp
builder.AddDotnetProject("api", "../src/Api/Api.csproj")
       .WithTsaReport();
```

App (`Program.cs`):

```csharp
#if DEBUG
app.MapTsaReport();
#endif
```
