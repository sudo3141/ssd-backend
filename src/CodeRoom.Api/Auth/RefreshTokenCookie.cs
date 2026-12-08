namespace CodeRoom.Api.Auth;

/// <summary>
/// The refresh token lives in an httpOnly cookie that is only sent to /api/auth/*.
/// SameSite=Strict blocks it on cross-site requests (CSRF); Secure keeps it off plain HTTP
/// everywhere except localhost, where browsers allow Secure cookies over http anyway.
/// </summary>
internal static class RefreshTokenCookie
{
    public const string Name = "coderoom_refresh";
    private const string Path = "/api/auth";

    public static string? Read(HttpRequest request) =>
        request.Cookies.TryGetValue(Name, out var value) && !string.IsNullOrWhiteSpace(value) ? value : null;

    public static void Write(HttpResponse response, string token, DateTimeOffset expiresAt) =>
        response.Cookies.Append(Name, token, Options(response.HttpContext.Request, expiresAt));

    public static void Delete(HttpResponse response) =>
        response.Cookies.Delete(Name, Options(response.HttpContext.Request, expiresAt: null));

    private static CookieOptions Options(HttpRequest request, DateTimeOffset? expiresAt) => new()
    {
        HttpOnly = true,
        Secure = request.IsHttps || !IsLocalhost(request),
        SameSite = SameSiteMode.Strict,
        Path = Path,
        Expires = expiresAt,
        IsEssential = true,
    };

    private static bool IsLocalhost(HttpRequest request) =>
        request.Host.Host is "localhost" or "127.0.0.1" or "[::1]";
}
