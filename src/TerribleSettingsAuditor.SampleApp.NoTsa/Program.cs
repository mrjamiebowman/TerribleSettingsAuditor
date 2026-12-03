using TerribleSettingsAuditor.SampleApp.NoTsa.Configuration;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

// Add services to the container.
builder.Services.AddControllers();

// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

/*************************************/
/*  native configuration validation  */
/*************************************/

// microsoft's documentation on options validation.
// https://learn.microsoft.com/en-us/aspnet/core/fundamentals/configuration/options?view=aspnetcore-11.0#options-validation
// https://learn.microsoft.com/en-us/aspnet/core/fundamentals/configuration/options?view=aspnetcore-11.0#run-options-validation-when-the-app-starts-with-validateonstart
// Position: https://learn.microsoft.com/en-us/aspnet/core/fundamentals/configuration/options?view=aspnetcore-10.0

builder.Services
    .AddOptions<BadConfiguration>()
    .BindConfiguration(BadConfiguration.Position)
    .ValidateDataAnnotations()
    .ValidateOnStart();

builder.Services
    .AddOptions<DatabaseConfiguration>()
    .BindConfiguration(DatabaseConfiguration.Position)
    .ValidateDataAnnotations()
    .ValidateOnStart();

/*************************************/
/*              build                */
/*************************************/

var app = builder.Build();

app.MapDefaultEndpoints();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();
app.UseAuthorization();
app.MapControllers();

app.Run();
