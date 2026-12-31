using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using DrinkTrack.Domain.Common;
using DrinkTrack.Domain.Participants;
using DrinkTrack.Domain.Ports;

namespace DrinkTrack.Application;

/// <summary>Las sesiones que se abren al entrar por el SSO. Quien llama guarda el valor en el navegador; aquí solo queda su hash.</summary>
public class Sessions(IAccessSessionRepository sessions, TimeProvider clock)
{
    /// <returns>El valor que identifica la sesión. No se puede volver a obtener.</returns>
    public async Task<string> OpenAsync(Me me, string? ssoSession, TimeSpan length, CancellationToken ct = default)
    {
        var value = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        var now = clock.Now();
        await sessions.RemoveExpiredAsync(now, ct);
        await sessions.AddAsync(new AccessSession(Hash(value), me.Id, me.IsAdmin, ssoSession, now + length), ct);
        return value;
    }

    /// <summary>De quién es, si sigue vigente.</summary>
    public async Task<Me?> FindAsync(string value, CancellationToken ct = default) =>
        await sessions.FindAsync(Hash(value), ct) is { } session && session.IsValidAt(clock.Now())
            ? new(session.ParticipantId, session.IsAdmin)
            : null;

    public Task CloseAsync(string value, CancellationToken ct = default) => sessions.RemoveAsync(Hash(value), ct);

    /// <summary>Al cerrarse en el SSO: la que diga o, si no dice cuál, todas las de esa persona.</summary>
    public Task CloseFromSsoAsync(string? ssoSession, CoreUserId? user, CancellationToken ct = default) =>
        sessions.RemoveFromSsoAsync(ssoSession, user, ct);

    private static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
