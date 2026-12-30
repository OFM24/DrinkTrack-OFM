using System.Buffers.Text;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using DrinkTrack.Application;
using DrinkTrack.Domain.Participants;
using DrinkTrack.Domain.Ports;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace DrinkTrack.Api.Security;

/// <summary>Sesión propia, abierta tras entrar por el SSO. En la base de datos solo está el hash de la cookie.</summary>
public class AccessSessions(IAccessSessionRepository sessions, IOptions<DrinkTrackOptions> options, IHostEnvironment environment, TimeProvider clock)
{
    public const string Scheme = "Session", Cookie = "drinktrack";

    public async Task OpenAsync(HttpContext http, Guid participant, bool admin, string? ssoSession)
    {
        var value = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        var length = TimeSpan.FromMinutes(options.Value.SessionMinutes);
        var now = clock.GetUtcNow().UtcDateTime;
        await sessions.RemoveExpiredAsync(now, http.RequestAborted);
        await sessions.AddAsync(new AccessSession(Hash(value), participant, admin, ssoSession, now + length), http.RequestAborted);
        http.Response.Cookies.Append(Cookie, value, CookieOptions(length));
    }

    public async Task CloseAsync(HttpContext http)
    {
        if (http.Request.Cookies[Cookie] is { Length: > 0 } value) await sessions.RemoveAsync(Hash(value), http.RequestAborted);
        http.Response.Cookies.Delete(Cookie, CookieOptions(null));
    }

    public async Task<Me?> FindAsync(string value, CancellationToken ct) =>
        await sessions.FindAsync(Hash(value), ct) is { } session && session.ExpiresAt > clock.GetUtcNow().UtcDateTime ? new(session.ParticipantId, session.IsAdmin) : null;

    private static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    // Lax, y no Strict: al llegar desde el SSO el navegador debe enviarla. Los cambios exigen además una cabecera propia.
    private CookieOptions CookieOptions(TimeSpan? length) => new() { HttpOnly = true, SameSite = SameSiteMode.Lax, Secure = !environment.IsDevelopment(), Path = "/", MaxAge = length };
}

public class SessionHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory log, UrlEncoder encoder, AccessSessions sessions) : AuthenticationHandler<AuthenticationSchemeOptions>(options, log, encoder)
{
    internal const string AdminClaim = "admin";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (Request.Cookies[AccessSessions.Cookie] is not { Length: > 0 } value) return AuthenticateResult.NoResult();
        if (await sessions.FindAsync(value, Context.RequestAborted) is not { } me) return AuthenticateResult.Fail("Sesión caducada.");
        return AuthenticateResult.Success(new(new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, me.Id.ToString()), new Claim(ClaimTypes.Role, me.IsAdmin ? AdminClaim : "")], Scheme.Name)), Scheme.Name));
    }
}

public static class PrincipalExtensions
{
    public static Me Me(this ClaimsPrincipal user) => new(Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!), user.HasClaim(ClaimTypes.Role, SessionHandler.AdminClaim));
}
