using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using CodeRoom.Api.Admin;
using CodeRoom.Api.Auth;
using CodeRoom.Api.ErrorHandling;
using CodeRoom.Api.Hubs;
using CodeRoom.Infrastructure;
using CodeRoom.Infrastructure.Rooms;
using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;
using Microsoft.AspNetCore.SignalR;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

// Machine-local, git-ignored overrides, e.g. appsettings.Live.local.json with the live DB password.
builder.Configuration.AddJsonFile(
    $"appsettings.{builder.Environment.EnvironmentName}.local.json", optional: true, reloadOnChange: true);

// Validation error keys use the JSON (camelCase) names, e.g. errors.password, like the frontend sends them.
builder.Services.AddControllers(options =>
        options.ModelMetadataDetailsProviders.Add(new SystemTextJsonValidationMetadataProvider()))
    // Enums travel as camelCase strings ("public", "owner") instead of numbers.
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
        // Malformed JSON / unknown enum values give a generic message instead of .NET type names.
        options.AllowInputFormatterExceptionMessages = false;
    });

// Every error response (exceptions, validation, 404s, 401s, ...) uses the same ProblemDetails shape.
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
{
    var request = context.HttpContext.Request;
    context.ProblemDetails.Instance ??= $"{request.Method} {request.Path}";
    context.ProblemDetails.Extensions.TryAdd("traceId", Activity.Current?.Id ?? context.HttpContext.TraceIdentifier);
});
builder.Services.AddExceptionHandler<AppExceptionHandler>();

builder.Services.AddOpenApi(options => options.AddDocumentTransformer((document, _, _) =>
{
    document.Info.Title = "CodeRoom API";
    document.Info.Version = "v1";
    return Task.CompletedTask;
}));

builder.Services.AddInfrastructure(builder.Configuration); // EF Core, Identity, JWT authentication
builder.Services.AddCodeRoomRateLimiting();
builder.Services.AddAdminArea(builder.Environment); // CMS: Razor Pages + admin cookie under /api/admin

// Real-time rooms (SignalR). JSON protocol with the same camelCase / enum-as-string conventions as the
// REST API; binary Yjs updates travel as base64 strings.
builder.Services.AddSignalR(options =>
    {
        options.MaximumReceiveMessageSize = 8 * 1024 * 1024; // compaction sends a whole document
        options.EnableDetailedErrors = builder.Environment.IsDevelopment();
        options.AddFilter<DomainExceptionHubFilter>();
    })
    .AddJsonProtocol(options =>
        options.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase)));
builder.Services.AddSingleton<RoomPresence>();
builder.Services.AddSingleton<IRoomEvents, SignalRRoomEvents>();

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages(); // 401/403/404/429 without a body also get a ProblemDetails body

await app.Services.InitializeDatabaseAsync(app.Configuration);

if (!app.Environment.IsProduction())
{
    app.MapOpenApi();                                                      // /openapi/v1.json
    app.MapScalarApiReference(options => options.WithTitle("CodeRoom API")); // /scalar
}

// In containers HTTPS ends at the host Nginx; the app itself only speaks HTTP on 8080.
if (app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.MapControllers();
app.MapRazorPages(); // /api/admin
app.MapHub<RoomHub>("/hubs/room");
app.MapHealthChecks("/api/health");

app.Run();
