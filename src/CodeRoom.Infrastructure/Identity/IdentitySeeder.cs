using CodeRoom.Domain.Authorization;
using CodeRoom.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CodeRoom.Infrastructure.Identity;

/// <summary>
/// Creates the application roles and, if Seed:AdminEmail and Seed:AdminPassword are configured,
/// a first administrator. Safe to run on every start: it never changes an existing account's password.
/// </summary>
internal static class IdentitySeeder
{
    public static async Task SeedAsync(IServiceProvider services, IConfiguration config)
    {
        var roles = services.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        var users = services.GetRequiredService<UserManager<User>>();
        var time = services.GetRequiredService<TimeProvider>();
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(IdentitySeeder));

        foreach (var role in Roles.All)
        {
            if (!await roles.RoleExistsAsync(role))
                await roles.CreateAsync(new IdentityRole<Guid>(role));
        }

        var email = config["Seed:AdminEmail"]?.Trim();
        var password = config["Seed:AdminPassword"];
        if (string.IsNullOrEmpty(email) || string.IsNullOrEmpty(password))
            return;

        var admin = await users.FindByEmailAsync(email);
        if (admin is null)
        {
            admin = new User
            {
                UserName = email,
                Email = email,
                EmailConfirmed = true,
                DisplayName = "Administrator",
                CreatedAt = time.GetUtcNow(),
            };

            var created = await users.CreateAsync(admin, password);
            if (!created.Succeeded)
            {
                // Don't crash the app over the seed account; the log says what to fix.
                logger.LogError("Could not create the seed admin {Email}: {Errors}",
                    email, string.Join(" ", created.Errors.Select(e => e.Description)));
                return;
            }

            logger.LogInformation("Seed admin {Email} created", email);
        }

        if (!await users.IsInRoleAsync(admin, Roles.Admin))
            await users.AddToRoleAsync(admin, Roles.Admin);
    }
}
