using CodeRoom.Infrastructure.Admin;
using CodeRoom.Infrastructure.Collaboration;
using CodeRoom.Infrastructure.Identity;
using CodeRoom.Infrastructure.Persistence;
using CodeRoom.Infrastructure.Rooms;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CodeRoom.Infrastructure;

public static class DependencyInjection
{
    // Matches the mariadb:11.8 image used in ssd-database.
    private static readonly MariaDbServerVersion ServerVersion = new(new Version(11, 8));

    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        var cs = config.GetConnectionString("Default");
        if (string.IsNullOrWhiteSpace(cs))
            throw new InvalidOperationException(
                "ConnectionStrings:Default is not set. Use user-secrets (Development), " +
                "appsettings.Live.local.json (Live) or the ConnectionStrings__Default env var (Production).");

        services.AddDbContext<AppDbContext>(o =>
            o.UseMySql(cs, ServerVersion, my =>
            {
                my.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName);
                // The backend and MariaDB are separate compose projects, so the backend may start first.
                my.EnableRetryOnFailure(maxRetryCount: 10, maxRetryDelay: TimeSpan.FromSeconds(10), errorNumbersToAdd: null);
            }));

        services.AddHealthChecks().AddDbContextCheck<AppDbContext>("database");

        services.AddIdentityAndJwt(config);

        services.AddScoped<RoomAuthorizer>();
        services.AddScoped<RoomService>();
        services.AddScoped<FileTreeService>();
        services.AddScoped<AdminService>(); // CMS

        // Real-time editing: one shared in-memory store, saved to the database in the background.
        // IRoomEvents (the SignalR broadcaster) is registered by the Api.
        services.AddSingleton<CollaborativeDocumentStore>();
        services.AddHostedService<DocumentFlushService>();

        return services;
    }

    /// <summary>
    /// When Database:MigrateOnStartup is true: applies pending EF Core migrations, then seeds the
    /// roles and the optional first admin (Seed:AdminEmail / Seed:AdminPassword).
    /// Off by default so a laptop pointed at the live database never changes it by accident.
    /// </summary>
    public static async Task InitializeDatabaseAsync(this IServiceProvider services, IConfiguration config)
    {
        if (!config.GetValue<bool>("Database:MigrateOnStartup"))
            return;

        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.MigrateAsync();
        await IdentitySeeder.SeedAsync(scope.ServiceProvider, config);
    }
}
