using System.Security.Claims;
using System.Text.Encodings.Web;
using DrinkTrack.Application;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace DrinkTrack.Api.Security;

/// <summary>La cookie de la sesión propia, abierta tras entrar por el SSO.</summary>
public class AccessSessions(Sessions sessions, IOptions<DrinkTrackOptions> options, IHostEnvironment environment)
{
    public const string Scheme = "Session",
        Cookie = "drinktrack";

    public async Task OpenAsync(HttpContext http, Me me, string? ssoSession)
    {
        var length = TimeSpan.FromMinutes(options.Value.SessionMinutes);
        var value = await sessions.OpenAsync(me, ssoSession, length, http.RequestAborted);
        http.Response.Cookies.Append(Cookie, value, CookieOptions(length));
    }

    public async Task CloseAsync(HttpContext http)
    {
        if (Value(http.Request) is { } value)
            await sessions.CloseAsync(value, http.RequestAborted);
        http.Response.Cookies.Delete(Cookie, CookieOptions(null));
    }

    /// <summary>Null si no trae ninguna.</summary>
    public static string? Value(HttpRequest request) => request.Cookies[Cookie] is { Length: > 0 } value ? value : null;

    // Lax, y no Strict: al llegar desde el SSO el navegador debe enviarla. Los cambios exigen además una cabecera propia.
    private CookieOptions CookieOptions(TimeSpan? length) =>
        new()
        {
            HttpOnly = true,
            SameSite = SameSiteMode.Lax,
            Secure = !environment.IsDevelopment(),
            Path = "/",
            MaxAge = length,
        };
}

public class SessionHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory log, UrlEncoder encoder, Sessions sessions)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, log, encoder)
{
    internal const string AdminClaim = "admin";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (AccessSessions.Value(Request) is not { } value)
            return AuthenticateResult.NoResult();
        if (await sessions.FindAsync(value, Context.RequestAborted) is not { } me)
            return AuthenticateResult.Fail("Sesión caducada.");
        Claim[] claims = [new(ClaimTypes.NameIdentifier, me.Id.ToString()), new(ClaimTypes.Role, me.IsAdmin ? AdminClaim : "")];
        return AuthenticateResult.Success(new(new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme.Name)), Scheme.Name));
    }
}

public static class PrincipalExtensions
{
    public static Me Me(this ClaimsPrincipal user) =>
        new(Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!), user.HasClaim(ClaimTypes.Role, SessionHandler.AdminClaim));
}
