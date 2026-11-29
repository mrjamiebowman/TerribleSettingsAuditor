using Microsoft.Extensions.Configuration;

var builder = DistributedApplication.CreateBuilder(args);

// app profile
var launchProfile = builder.Configuration.GetValue<string>("LAUNCH_PROFILE") ?? "DEV";

// projects (paths are relative to the AppHost directory)
builder.AddDotnetProject("api-sampleapp", "../../src/TerribleSettingsAuditor.SampleApp/TerribleSettingsAuditor.SampleApp.csproj",
           options => options.LaunchProfileName = launchProfile)
       // screen settings on startup so the TSA metrics show up in the dashboard
       .WithEnvironment("TSA__ScreenOnStartup", "true");

builder.AddDotnetProject("terriblesettingsauditor-sampleapp-notsa", "../../src/TerribleSettingsAuditor.SampleApp.NoTsa/TerribleSettingsAuditor.SampleApp.NoTsa.csproj");

builder.Build().Run();
