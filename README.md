# Terrible Settings Auditor (TSA)
Terrible Settings Auditor is an independent developer tool and is not affiliated with or endorsed by the Transportation Security Administration.   

An open-source modern .NET tool that audits, validates your application's configuration and environment.

"We screen your app settings before they crash on takeoff."

## 🛠️ How does it work?
Let's start with how modern .NET handles configuration to understand where this tool steps in.

### Modern .NET's Configuration Store
Modern .NET is based around a `Configuration Store` that can source multiple locations. For example, applications can include settings from User Secrets, Environment Variables, Azure App Configuration, appSettings.json, and more. The last store referenced will always win when looking up configuration keys. 

**Verifying the individual sources alone doesn't always proove that the configuration is correct when the application runs.**

```mermaid
flowchart LR
    subgraph Sources["Configuration Sources"]
        US["User Secrets"]
        EV["Environment Variables"]
        AAC["Azure App Configuration"]
        APP["appsettings.json"]
        APPOV["appsettings.overrides.json"]
    end

    CS["Configuration Store"]
    APPCTX["Application"]

    US --> CS
    EV --> CS
    AAC --> CS
    APP --> CS
    APPOV --> CS

    CS --> APPCTX
```

#### Sample Configuration Bootstrapping
```csharp
builder.Configuration
    .AddJsonFile("appsettings.json", optional: false, reloadOnChange: true)
    .AddUserSecrets<Program>(optional: true)
    .AddEnvironmentVariables()
    .AddJsonFile("appsettings.overrides.json", optional: false, reloadOnChange: true);
```

The problem with validating configuration in a single source is that it doesn't check what the application is using at runtime. When .NET injects the configuration it's using the store that loaded last with that value.

### Configuration Race Condition Explained
In this example, I'm creating and injecting 2 configuration classes to show how .NET handles this.

![Configuration Setup](.docs/configuration-setup.png) 

The first configuration class.   

![First Configuration Class](.docs/configuration-value-1.png) 

The second configuration class.   

![Second Configuration Class](.docs/configuration-value-2.png) 

In the end... the Configuration class that is injected last wins!

![Configuration Race Condition](.docs/configuration-race-condition.png) 

This ultimately means that validating configuration at the source doesn't necessarily mean that the application will start succesfully.   

We believe that having a tool that can run at multiple steps of the development process will help navigate these issues. For example, local development, CI/CD pipelines, deployments, and on-demand as configuration can change.   

### .NET DataAnnotations Validation
This tool pairs with .NET's built-in DataAnnotations validation. This allows developers to use attributes to validate configuration classes and properties. TSA generates a report from this.   

#### Disadvantages
- Runs on Startup (past deployment gates)
- In a failed state, blocks startup with errors.
- Doesn't run on demand.
- Isn't CI/CD pipeline friendly.

### Our Solution
We see the missing piece here as being able to run configuration validation ("screening") on demand against any environment, generate reports, and output that to a command prompt or CI/CD pipeline. We also believe in making quality software that doesn't couple and force or trap developers into using our product. If you decide not to use this, uninstall "core" and remove the bootstrapping code and add in validations. This process wraps Data Annotations and turns it into a report.

#### Additional Features
Work in progress... but we want to extend this to generate schemas and do even more!


## 📦 NuGet Packages

### TerribleSettingsAuditor
* Shared logic for adding command-line interface used in validating configuration often used in CI/CD pipelines.    

### TerribleSettingsAuditor.Abstractions
* Low-level package for attributes and configuration. (.NET Standard 2.0 for max compatibility)

### TerribleSettingsAuditor.Aspire.Hosting
* .NET Aspire integration that adds a **TSA Report** button to the Aspire dashboard. **Local development only.** See [.NET Aspire Dashboard Report](#-net-aspire-dashboard-report-local-development-only).

## 📓 Attributes   
We used creative names to distinguish our attributes.

* Luggage – Configuration class the app can carry along.

* LuggageItem - Individual configuration property. Can be used to identify secrets.

## Sample
It's very simple to set up. 

For the in-house configuration classes add the `[Luggage]` attribute to the class. This helps TSA find your configuration classes. 

### Configuration
TSA tracks your configuration by using attributes. `[Luggage]` applies to the classs and `[LuggageItem]` applies to the properties.

```csharp
[Luggage("Databases", "Database Connection strings")]
public class DatabaseConfiguration
{
    /// <summary>
    ///  Configuration Key. (i.e., Database:ConnectionStringSampleApp)
    /// </summary>
    public const string Position = "Database";
    
    [Required]
    [LuggageItem("SampleApp Connection String", true)]
    public string? ConnectionStringSampleApp { get; set; }

    [Required]
    [LuggageItem("UsersDb Connection String", true)]
    public string? ConnectionStringUsersDb { get; set; }
}
```

### BootStrapping (Program.cs)
We'll need to include this.

```csharp
// tsa
builder.AddTerribleSettingsAuditor();

var app = builder.Build();

// tsa
await app.UseTerribleSettingsAuditorAsync(args)
```

#### AddTerribleSettingsAuditor()
Configures how Terrible Settings Auditor should operate by default. These can also be set in the `TSA` configuration section.

| Setting | Default | Description |
|---|---|---|
| `MaxMaskedValueLength` | `30` | Max length of a masked (`Padded`) value on the report. |
| `MaxFullValueLength` | `50` | Max length of a fully exposed (`Full`) value; longer values are truncated with `...`. |

Set either to `null` or `0` to disable the limit.

#### app.UseTerribleSettingsAuditorAsync(args)
This line takes command line arguments and processes them to handle running tsa commands against the app.   

### CLI Commands
We can now run CLI commands through the `LaunchSettings.json` file or through terminal.

* `dotnet run MyApp.dll tsa --screen`
* `MyApp.exe tsa --screen`

### Screening Report
This is meant to be a paradoy and to make this process fun.   

![Screening Report](.docs/tsa-screen.png) 

## 🚨 .NET Aspire Dashboard Report (Local Development only)

`TerribleSettingsAuditor.Aspire.Hosting` adds a **TSA Report** button to the Aspire dashboard. Clicking it screens the running app's settings and shows the report in a dialog.

> [!CAUTION]
> **This feature exposes your application's configuration over HTTP.** It exists for local development with the Aspire AppHost and **must never run in production**. Read [Protections](#protections) before using it.

### Usage

AppHost:

```csharp
builder.AddDotnetProject("api", "../src/Api/Api.csproj")
       .WithTsaReport();
```

App (`Program.cs`). Always wrap the call in `#if DEBUG`:

```csharp
#if DEBUG
app.MapTsaReport();
#endif
```

### How dangerous is it?

If the endpoint were ever reachable in production, anyone who could call it would see:

* every configuration section and setting name, and which settings are required or failing
* every value marked `Expose = ExposeMethod.Full`, in plain text (tenant IDs, client IDs, URLs, hostnames)
* the visible part of masked secrets (e.g. `ShowLeft = 25` shows the start of a connection string, including the server name)
* **any secret you forgot to mark `Secret = true`** while setting `Expose = ExposeMethod.Full`, **in plain text**

That is enough to map your infrastructure, and in the worst case to read credentials. Treat it like a debug console.

### Protections

The endpoint (`/_tsa/report`) is protected in layers. **Every gate must pass**, or the route is never mapped or the request gets a `404` that looks exactly like a missing route.

#### Build

| Protection | What it does | What it stops |
|---|---|---|
| **`#if DEBUG` at the call site** | `app.MapTsaReport()` is only compiled into Debug builds. | A Release build never references the route at all. |
| **Debug-build check in the library** | `MapTsaReport()` does nothing unless the app's entry assembly was compiled with optimizations disabled. | Release builds, even if someone removes the `#if DEBUG`. |

#### Environment

| Protection | What it does | What it stops |
|---|---|---|
| **Development only, no override** | The route is only mapped when `ASPNETCORE_ENVIRONMENT` is `Development`. There is no `allowOutsideDevelopment` switch to turn this off. | Staging and production environments. |

#### Key

| Protection | What it does | What it stops |
|---|---|---|
| **Random key per run** | The AppHost generates a new 256-bit key (`RandomNumberGenerator`) every time it starts. | Guessing or reusing a key. |
| **Environment variable only** | The key is read only from the `TSA__ReportKey` environment variable, never from appsettings, user secrets, Key Vault or App Configuration. | Keys committed to config files or pulled in from shared config stores. |
| **Minimum length** | Keys shorter than 32 characters are rejected: the route is not mapped and a warning is logged. | Weak, hand-typed keys. |
| **In memory only** | The key lives in the AppHost and the app's process for that run. It is never written to disk or committed. | Keys leaking through files or source control. |
| **Run mode only** | The key is only added during a local `aspire run`. `aspire publish` / `azd deploy` output never contains it. | A deployed app ever having a key (no key means no route). |

#### Request

| Protection | What it does | What it stops |
|---|---|---|
| **Loopback only** | The request must come from the same machine. | Requests from the network or the internet. |
| **No proxies** | Requests carrying `X-Forwarded-*`, `Forwarded`, `X-Real-IP` or `X-Original-For` headers are rejected. | Requests relayed by a reverse proxy on the same host, which would otherwise look local. |
| **Key header must match** | `X-TSA-Report-Key` must equal this run's key, compared in constant time. | Anyone without this run's key, and timing attacks. |
| **Indistinguishable 404** | A missing gate, wrong key or bad origin all return a plain `404`. | Attackers discovering that the endpoint exists. |

#### Visibility

| Protection | What it does | What it stops |
|---|---|---|
| **Hidden from OpenAPI/Scalar** | The route is excluded from API descriptions. | The endpoint being listed in API docs. |
| **`Cache-Control: no-store`** | Responses are never cached. | Reports left behind in browser or proxy caches. |
| **Startup warning** | Whenever the route is mapped, the app logs `DANGER: TSA report endpoint mapped…`. | The endpoint ever being on silently. |
| **Alertable metric** | `tsa.report.endpoint.enabled` reports `1` for as long as the route is mapped. See [Alerting](#alerting). | The endpoint being on anywhere without someone being paged. |

#### Report contents

| Protection | What it does | What it stops |
|---|---|---|
| **Secrets are masked** | Values marked `Secret = true` are only shown padded (`clie****`), never in full. | Full secrets in the report. |
| **No defaults for secrets** | Default values are never shown for secrets. | Secret defaults defined in code leaking. |

### Alerting

Add TSA's metrics to every app's OpenTelemetry setup, **including production**, so a mistake can be detected:

```csharp
builder.Services.AddOpenTelemetry()
    .WithMetrics(metrics => metrics.AddTerribleSettingsAuditor());
```

Then alert on this gauge:

| Metric | Value | Tags |
|---|---|---|
| `tsa.report.endpoint.enabled` | `1` while the report endpoint is mapped, from startup until the app stops | `deployment.environment.name`, `host.name`, `url.path` |

* **Alert on any value > 0** outside local development. It means an app is running with an endpoint that exposes its configuration. Treat it as a security incident.
* **No metric is the normal, safe state.** The gauge is only reported once `MapTsaReport()` actually maps the route, so production apps should never report it at all.
* It fires at startup, before anyone calls the endpoint. You don't have to wait for an attacker to hit it.

Example (Prometheus with OTLP ingestion; the service name arrives as `job`). Adjust names and labels for your backend:

```yaml
- alert: TsaReportEndpointEnabled
  expr: max by (job, instance, host_name, deployment_environment_name) (tsa_report_endpoint_enabled) > 0
  for: 0m
  labels:
    severity: critical
  annotations:
    summary: "TSA report endpoint is enabled on {{ $labels.job }} ({{ $labels.host_name }})"
    description: "This endpoint exposes application configuration and must never run outside local development."
```

The other TSA metrics are useful alongside it:

| Metric | Type | Tags | Use |
|---|---|---|---|
| `tsa.report.requests` | Counter | `tsa.outcome` (`pass`, `fail`, `rejected`), `tsa.reject_reason` (`not_loopback`, `invalid_key`) | `rejected` means something is probing the endpoint. |
| `tsa.report.duration` | Histogram (s) | `tsa.outcome` | How long a screening takes. |
| `tsa.settings.total` / `tsa.settings.failed` | Gauge | `tsa.configuration` | Settings audited / failing per section in the latest report. |

### How the key stays in sync with Aspire

There is nothing to configure or store:

1. When you `aspire run` (or F5 the AppHost), `WithTsaReport()` generates a **new 256-bit random key** for that run.
2. The AppHost injects it into the app as the `TSA__ReportKey` environment variable.
3. The dashboard's **TSA Report** button sends the same key in the `X-TSA-Report-Key` header.
4. When the AppHost stops, the key is gone, and a new one is generated next run.


## ⚖️ Legal Disclaimer & Parody Notice

**Terrible Settings Auditor (TSA)** is a developer tool, an educational experiment, and a work of parody. 

* **No Affiliation:** This project is completely independent. It is not affiliated with, endorsed by, sponsored by, or associated with the U.S. Department of Homeland Security, the Transportation Security Administration, any federal or state government agency, or any commercial airline.

* **Purely Satirical:** The acronym "TSA," the ASCII airplanes, and the character commentary are used entirely for comedic effect to mock the concept of "security theater" as it applies to software development. All jokes, and absurd warnings are fictional.

* **Use at Your Own Risk:** While the tool checks real `.NET` configuration issues, the authors assume no liability for missed vulnerabilities, disrupted workflows, or hurt feelings. Always practice real security—don't just play theater.
