using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi;
using PersonalExecutive.Api.Configuration;
using PersonalExecutive.Api.Health;
using PersonalExecutive.Api.Middleware;
using PersonalExecutive.Api.Migrations;
using PersonalExecutive.Api.Modules.Assistant;
using PersonalExecutive.Api.Modules.Calendar;
using PersonalExecutive.Api.Modules.Dashboard;
using PersonalExecutive.Api.Modules.Gmail;
using PersonalExecutive.Api.Modules.Google;
using PersonalExecutive.Api.Modules.Memory;
using PersonalExecutive.Api.Modules.Tasks;
using PersonalExecutive.Application.Assistant;
using PersonalExecutive.Application.Common;
using PersonalExecutive.Application.Tasks;
using PersonalExecutive.Infrastructure;
using System.Text.Json;
using System.Text.Json.Serialization;

const string DefaultUrl = "http://127.0.0.1:5080";

var builder = WebApplication.CreateBuilder(args);

// Kestrel binding: ASPNETCORE_URLS / "Urls" (launchSettings applicationUrl in Development)
// wins; otherwise stay on the loopback interface only. The API never binds to 0.0.0.0.
var configuredUrls = builder.Configuration["urls"];
var effectiveUrls = string.IsNullOrWhiteSpace(configuredUrls) ? DefaultUrl : configuredUrls;
if (string.IsNullOrWhiteSpace(configuredUrls))
{
    builder.WebHost.UseUrls(DefaultUrl);
}

builder.Services.AddDatabaseOptions(builder.Configuration);
builder.Services.AddAppOptions(builder.Configuration);
builder.Services.AddAiOptions(builder.Configuration);
builder.Services.AddGoogleOptions(builder.Configuration);
builder.Services.AddGmailOptions(builder.Configuration);
builder.Services.AddCalendarOptions(builder.Configuration);
builder.Services.AddDashboardOptions(builder.Configuration);
builder.Services.AddInfrastructure();
builder.Services.AddAssistantModule();

// Data Protection (key ring outside the repository), the Google token client and the
// connection/token services.
builder.Services.AddGoogleModule(builder.Configuration);

// Gmail reads: the fake client without Google:ClientId, the live one otherwise.
builder.Services.AddGmailModule();

// Calendar reads and approval-gated event creation: the fake client without Google:ClientId.
builder.Services.AddCalendarModule();

// Dashboard (daily planning) facts: the briefing and the daily summary, read-only, no AI.
builder.Services.AddDashboardModule();

// Memory (D-015): the saved notes of the user, their REST API and the prompt block.
builder.Services.AddMemoryModule();

builder.Services.AddSingleton<IClock>(serviceProvider =>
    new SystemClock(
        serviceProvider.GetRequiredService<TimeProvider>(),
        serviceProvider.GetRequiredService<IOptions<AppOptions>>().Value.ResolveTimeZone()));
builder.Services.AddScoped<ITaskService, TaskService>();
builder.Services.AddScoped<ICategoryService, CategoryService>();

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

builder.Services.AddHealthChecks()
    .AddCheck<PostgresHealthCheck>("postgres", tags: [HealthTags.Ready]);

builder.Services.AddScoped<IDatabaseMigrator, EfDatabaseMigrator>();
builder.Services.AddScoped<MigrationRunner>();

builder.Services.AddEndpointsApiExplorer();
builder.Services.ConfigureHttpJsonOptions(options =>
{
    // Enums travel as camelCase strings ("inProgress"), and a bad value is a 400 from the
    // validators because request DTOs carry enum-like values as strings.
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
});
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Personal Executive Agent API",
        Version = "v1",
        Description = "Local-first personal executive assistant API (single user).",
    });
});

var app = builder.Build();

// The assistant tools are checked eagerly (in a scope, because the executable tools are scoped):
// a bad tool name or schema fails the host here instead of on the first assistant request.
using (var startupScope = app.Services.CreateScope())
{
    AssistantToolsStartupCheck.Run(
        startupScope.ServiceProvider.GetRequiredService<AssistantToolCatalog>(),
        startupScope.ServiceProvider.GetServices<IAssistantTool>());
}

app.UseExceptionHandler();
app.UseStatusCodePages();

if (!OperatingSystem.IsWindows())
{
    app.Logger.LogWarning(
        "Data Protection keys are stored unencrypted at rest on this platform (DPAPI is Windows only). " +
        "The Google tokens are encrypted, but the key ring at {KeyRingPath} is protected by file permissions only.",
        app.Configuration["Google:KeyRingPath"] is { Length: > 0 } configuredKeyRing
            ? Environment.ExpandEnvironmentVariables(configuredKeyRing)
            : GoogleRegistration.DefaultKeyRingPath());
}

if (app.Environment.IsDevelopment() || app.Configuration.GetValue("Swagger:Enabled", false))
{
    app.UseSwagger();
    app.UseSwaggerUI(options => options.SwaggerEndpoint("/swagger/v1/swagger.json", "Personal Executive Agent API v1"));
}

app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    // Liveness: the process is up. No checks run, so the database is never touched.
    Predicate = _ => false,
    ResponseWriter = HealthCheckResponseWriter.WriteAsync,
}).WithMetadata(HealthCheckResponseWriter.AllowedMethods);

app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = registration => registration.Tags.Contains(HealthTags.Ready),
    ResponseWriter = HealthCheckResponseWriter.WriteAsync,
}).WithMetadata(HealthCheckResponseWriter.AllowedMethods);

app.MapTasksModule();
app.MapAssistantModule();
app.MapGoogleModule();
app.MapGmailModule();
app.MapCalendarModule();
app.MapDashboardModule();
app.MapMemoryModule();

app.Logger.LogInformation(
    "Starting {Service} in the {Environment} environment, listening on {Urls}",
    HealthCheckResponseWriter.ServiceName,
    app.Environment.EnvironmentName,
    effectiveUrls);

await using (var scope = app.Services.CreateAsyncScope())
{
    await scope.ServiceProvider.GetRequiredService<MigrationRunner>().RunAsync();
}

await app.RunAsync();

/// <summary>Entry point marker so integration tests can reference the API assembly.</summary>
public partial class Program
{
}
