using System.Diagnostics;
using CodeRoom.Api.ErrorHandling;
using CodeRoom.Infrastructure;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

// Machine-local, git-ignored overrides, e.g. appsettings.Live.local.json with the live DB password.
builder.Configuration.AddJsonFile(
    $"appsettings.{builder.Environment.EnvironmentName}.local.json", optional: true, reloadOnChange: true);

builder.Services.AddControllers();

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

builder.Services.AddInfrastructure(builder.Configuration);

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

await app.Services.MigrateDatabaseAsync(app.Configuration);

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

app.UseAuthorization();
app.MapControllers();
app.MapHealthChecks("/api/health");

app.Run();
