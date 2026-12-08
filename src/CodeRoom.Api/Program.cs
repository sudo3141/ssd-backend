using CodeRoom.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

// Machine-local, git-ignored overrides, e.g. appsettings.Live.local.json with the live DB password.
builder.Configuration.AddJsonFile(
    $"appsettings.{builder.Environment.EnvironmentName}.local.json", optional: true, reloadOnChange: true);

builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddInfrastructure(builder.Configuration);

var app = builder.Build();

await app.Services.MigrateDatabaseAsync(app.Configuration);

if (!app.Environment.IsProduction())
{
    app.MapOpenApi();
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
