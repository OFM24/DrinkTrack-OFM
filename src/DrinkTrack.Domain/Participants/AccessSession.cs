namespace DrinkTrack.Domain.Participants;

/// <summary>Sesión abierta tras entrar por el SSO. Del valor de la cookie solo se guarda el hash.</summary>
public class AccessSession
{
    private AccessSession() { }

    public AccessSession(string hash, Guid participantId, bool isAdmin, string? ssoSession, DateTime expiresAt) =>
        (Hash, ParticipantId, IsAdmin, SsoSession, ExpiresAt) = (hash, participantId, isAdmin, ssoSession, expiresAt);

    public string Hash { get; private set; } = null!;
    public Guid ParticipantId { get; private set; }

    /// <summary>Lo dice el SSO al entrar, y vale lo que la sesión.</summary>
    public bool IsAdmin { get; private set; }
    public string? SsoSession { get; private set; }
    public DateTime ExpiresAt { get; private set; }

    public bool IsValidAt(DateTime nowUtc) => nowUtc < ExpiresAt;
}
