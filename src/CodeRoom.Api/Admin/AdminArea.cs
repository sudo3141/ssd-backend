using System.Security.Claims;
using CodeRoom.Domain.Authorization;
using CodeRoom.Domain.Entities;
using CodeRoom.Infrastructure.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.ApplicationModels;

namespace CodeRoom.Api.Admin;

/// <summary>
/// The CMS: server-rendered Razor Pages under /api/admin (spec FR6, UC7, UC9, UC19).
///
/// The REST API authenticates with a bearer token the React app keeps in memory, which a normal browser
/// page load cannot send. The admin area therefore has its own login page and its own cookie
/// (HttpOnly, SameSite=Strict, scoped to /api/admin), issued only to accounts with the Admin role.
/// Forms are protected by Razor Pages' built-in antiforgery tokens.
/// </summary>
public static class AdminArea
{
    public const string Scheme = "AdminCookie";
    public const string Policy = "AdminArea";
    public const string BasePath = "/api/admin";

    public static IServiceCollection AddAdminArea(this IServiceCollection services, IWebHostEnvironment env)
    {
        services.AddRazorPages(options =>
        {
            options.RootDirectory = "/Admin/Pages";
            options.Conventions.Add(new PrefixPageRoutes(BasePath.TrimStart('/')));
            options.Conventions.AuthorizeFolder("/", Policy);
            options.Conventions.AllowAnonymousToPage("/Login");
        });

        // /api/admin/users/edit/... rather than /api/admin/Users/Edit/... (API routes are already lowercase).
        services.Configure<RouteOptions>(options => options.LowercaseUrls = true);

        services.AddAuthentication()
            .AddCookie(Scheme, options =>
            {
                options.Cookie.Name = "coderoom_admin";
                options.Cookie.Path = BasePath;
                options.Cookie.HttpOnly = true;
                options.Cookie.SameSite = SameSiteMode.Strict;
                options.Cookie.SecurePolicy = env.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
                options.ExpireTimeSpan = TimeSpan.FromHours(8);
                options.SlidingExpiration = true;
                options.LoginPath = BasePath + "/login";
                options.LogoutPath = BasePath + "/logout";
                options.AccessDeniedPath = BasePath + "/login";
                options.Events.OnValidatePrincipal = ValidateStillAdminAsync;
            });

        services.AddAuthorizationBuilder().AddPolicy(Policy, policy => policy
            .AddAuthenticationSchemes(Scheme)
            .RequireAuthenticatedUser()
            .RequireRole(Roles.Admin));

        return services;
    }

    /// <summary>The cookie's claims, in the same shape as the JWT's so <c>User.GetUserId()</c> works everywhere.</summary>
    public static ClaimsPrincipal CreatePrincipal(User user) =>
        new(new ClaimsIdentity(
            [
                new Claim(AuthClaimTypes.UserId, user.Id.ToString()),
                new Claim(AuthClaimTypes.Name, user.DisplayName),
                new Claim(AuthClaimTypes.Role, Roles.Admin),
                new Claim(SecurityStampClaim, user.SecurityStamp ?? ""),
            ],
            Scheme, AuthClaimTypes.Name, AuthClaimTypes.Role));

    private const string SecurityStampClaim = "security_stamp";

    /// <summary>
    /// Runs on every admin request: an account that was deleted, blocked, demoted or whose password changed
    /// (new security stamp) loses access immediately instead of when the cookie expires.
    /// </summary>
    private static async Task ValidateStillAdminAsync(CookieValidatePrincipalContext context)
    {
        var users = context.HttpContext.RequestServices.GetRequiredService<UserManager<User>>();
        var id = context.Principal?.FindFirst(AuthClaimTypes.UserId)?.Value;
        var user = id is null ? null : await users.FindByIdAsync(id);

        var valid = user is not null
            && !await users.IsLockedOutAsync(user)
            && await users.IsInRoleAsync(user, Roles.Admin)
            && context.Principal!.FindFirst(SecurityStampClaim)?.Value == (user.SecurityStamp ?? "");

        if (!valid)
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(Scheme);
        }
    }

    /// <summary>Serves every page in /Admin/Pages under /api/admin (Nginx forwards /api to this container).</summary>
    private sealed class PrefixPageRoutes(string prefix) : IPageRouteModelConvention
    {
        public void Apply(PageRouteModel model)
        {
            foreach (var selector in model.Selectors)
            {
                selector.AttributeRouteModel!.Template =
                    AttributeRouteModel.CombineTemplates(prefix, selector.AttributeRouteModel.Template);
            }
        }
    }
}
