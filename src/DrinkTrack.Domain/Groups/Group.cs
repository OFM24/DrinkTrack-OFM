using System.Security.Cryptography;
using DrinkTrack.Domain.Common;

namespace DrinkTrack.Domain.Groups;

public enum GroupRole
{
    Member,
    Admin,
}

public class GroupMember
{
    private GroupMember() { }

    internal GroupMember(Guid participantId, GroupRole role, DateTime joinedAt) =>
        (ParticipantId, Role, JoinedAt) = (participantId, role, joinedAt);

    public Guid Id { get; private set; } = Guid.CreateVersion7();
    public Guid ParticipantId { get; private set; }
    public GroupRole Role { get; private set; }
    public DateTime JoinedAt { get; private set; }

    internal void Become(GroupRole role) => Role = role;
}

/// <summary>Una peña. Solo sus miembros ven su ranking, sus eventos y lo que se apunta en ella, y se entra con el código.</summary>
public class Group : AggregateRoot
{
    public const int MaxMembers = 200;
    private const string Alphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789"; // Sin los que se confunden al dictarlo.
    private readonly List<GroupMember> _members = [];

    private Group() { }

    public Group(Guid creator, string name, string? description, DateTime nowUtc)
    {
        Describe(name, description);
        (InviteCode, CreatedAt) = (NewCode(), nowUtc);
        _members.Add(new(creator, GroupRole.Admin, nowUtc));
    }

    public string Name { get; private set; } = "";
    public string? Description { get; private set; }
    public string InviteCode { get; private set; } = "";
    public DateTime CreatedAt { get; private set; }
    public IReadOnlyList<GroupMember> Members => _members;

    public bool Has(Guid participant) => _members.Any(m => m.ParticipantId == participant);

    public bool IsAdmin(Guid participant) => _members.Any(m => m.ParticipantId == participant && m.Role == GroupRole.Admin);

    public void Edit(Guid by, string name, string? description)
    {
        DemandAdmin(by);
        Describe(name, description);
    }

    public void RenewCode(Guid by)
    {
        DemandAdmin(by);
        InviteCode = NewCode();
    }

    /// <summary>Entrar dos veces no hace nada.</summary>
    public void Join(Guid participant, string code, DateTime nowUtc)
    {
        if (CleanCode(code) != InviteCode)
            throw new NotFoundException("Ningún grupo tiene ese código.");
        if (Has(participant))
            return;
        if (_members.Count >= MaxMembers)
            throw new DomainException($"Un grupo admite hasta {MaxMembers} personas.");
        _members.Add(new(participant, GroupRole.Member, nowUtc));
    }

    public void ChangeRole(Guid by, Guid participant, GroupRole role)
    {
        DemandAdmin(by);
        if (!Enum.IsDefined(role))
            throw new DomainException("El rol no es válido.");
        var member = Find(participant);
        if (role == GroupRole.Member && member.Role == GroupRole.Admin && _members.Count(m => m.Role == GroupRole.Admin) == 1)
            throw new DomainException("El grupo necesita al menos un administrador.");
        member.Become(role);
    }

    /// <summary>Uno se va cuando quiere; a los demás los saca un administrador. Si se va el último, le releva quien más tiempo lleva.</summary>
    /// <returns>True si el grupo se queda vacío y ya no tiene sentido.</returns>
    public bool Remove(Guid by, Guid participant)
    {
        if (by != participant)
            DemandAdmin(by);
        _members.Remove(Find(participant));
        if (_members.Count > 0 && _members.All(m => m.Role != GroupRole.Admin))
            _members.MinBy(m => (m.JoinedAt, m.Id))!.Become(GroupRole.Admin);
        return _members.Count == 0;
    }

    public static string CleanCode(string? code) => new([.. (code ?? "").ToUpperInvariant().Where(char.IsLetterOrDigit)]);

    private void Describe(string name, string? description) =>
        (Name, Description) = (Text.Required(name, 60, "El nombre"), Text.Optional(description, 300, "La descripción"));

    private GroupMember Find(Guid participant) =>
        _members.SingleOrDefault(m => m.ParticipantId == participant) ?? throw new NotFoundException("Esa persona no está en el grupo.");

    private void DemandAdmin(Guid by)
    {
        if (!IsAdmin(by))
            throw new ForbiddenException("Solo un administrador del grupo puede hacerlo.");
    }

    private static string NewCode() => RandomNumberGenerator.GetString(Alphabet, 8);
}
