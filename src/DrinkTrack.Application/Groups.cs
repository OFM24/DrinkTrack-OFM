using DrinkTrack.Domain.Common;
using DrinkTrack.Domain.Groups;
using DrinkTrack.Domain.Ports;
using DrinkTrack.Domain.Rounds;

namespace DrinkTrack.Application;

public sealed record GroupData(string Name, string? Description = null);

public sealed record MemberView(PersonView Person, GroupRole Role, bool IsMe);

public sealed record GroupView(
    Guid Id,
    string Name,
    string? Description,
    string InviteCode,
    bool IsAdmin,
    IReadOnlyList<MemberView> Members
);

/// <param name="NextToPay">Null si nadie debe ninguna.</param>
public sealed record BalanceView(IReadOnlyList<BalanceRow> People, PersonView? NextToPay);

public sealed record BalanceRow(PersonView Person, bool IsMe, int Rounds, int Given, int Received, int Net);

public class Groups(
    IGroupRepository groups,
    IParticipantRepository participants,
    IRoundRepository rounds,
    Access access,
    IUnitOfWork unit,
    TimeProvider clock
)
{
    public async Task<IReadOnlyList<GroupView>> ListAsync(Me me, CancellationToken ct = default) =>
        await ViewsAsync(me, await groups.OfAsync(me.Id, ct), ct);

    public async Task<GroupView> GetAsync(Me me, Guid id, CancellationToken ct = default) =>
        await ViewAsync(me, await access.GroupAsync(me, id, ct), ct);

    public async Task<GroupView> CreateAsync(Me me, GroupData data, CancellationToken ct = default)
    {
        var group = new Group(me.Id, data.Name, data.Description, clock.Now());
        groups.Add(group);
        await unit.SaveAsync(ct);
        return await ViewAsync(me, group, ct);
    }

    public async Task<GroupView> JoinAsync(Me me, string code, CancellationToken ct = default)
    {
        var joined = await unit.InTurnAsync(
            async () =>
            {
                var group = await groups.FindByCodeAsync(Group.CleanCode(code), ct)
                    ?? throw new NotFoundException("Ningún grupo tiene ese código.");
                group.Join(me.Id, code, clock.Now());
                await unit.SaveAsync(ct);
                return group;
            },
            ct
        );
        return await ViewAsync(me, joined, ct);
    }

    public Task<GroupView> EditAsync(Me me, Guid id, GroupData data, CancellationToken ct = default) =>
        ChangeAsync(me, id, g => g.Edit(me.Id, data.Name, data.Description), ct);

    public Task<GroupView> RenewCodeAsync(Me me, Guid id, CancellationToken ct = default) =>
        ChangeAsync(me, id, g => g.RenewCode(me.Id), ct);

    public Task<GroupView> ChangeRoleAsync(Me me, Guid id, Guid person, GroupRole role, CancellationToken ct = default) =>
        ChangeAsync(me, id, g => g.ChangeRole(me.Id, person, role), ct);

    /// <summary>Al irse la última persona, el grupo se borra con sus eventos.</summary>
    public Task RemoveAsync(Me me, Guid id, Guid person, CancellationToken ct = default) =>
        unit.InTurnAsync(
            async () =>
            {
                var group = await access.GroupAsync(me, id, ct);
                if (group.Remove(me.Id, person))
                    groups.Remove(group);
                (await participants.FindAsync(person, ct))?.ForgetGroup(id);
                await unit.SaveAsync(ct);
            },
            ct
        );

    public async Task<BalanceView> BalanceAsync(Me me, Guid? group, Guid? @event, CancellationToken ct = default)
    {
        var scope = await access.ScopeAsync(me, group, @event, ct);
        if (scope is { Group: null, Event: null })
            throw new DomainException("Indica un grupo o un evento.");
        var people = scope.Participants ?? [.. scope.Event!.Participants.Select(p => p.ParticipantId)];
        var balances = RoundBalanceService.Balance(await rounds.FactsAsync(group, @event, null, ct), people);
        var aliases = await participants.AliasesAsync(people, ct);
        return new([.. balances.Select(Row)], RoundBalanceService.NextToPay(balances) is { } next ? Person(next) : null);

        BalanceRow Row(RoundBalance b) => new(Person(b.ParticipantId), b.ParticipantId == me.Id, b.Rounds, b.Given, b.Received, b.Net);
        PersonView Person(Guid id) => new(id, aliases.Alias(id));
    }

    // En su turno, como al entrar y al irse: que quede un administrador, y que el grupo se borre solo si está vacío, depende de todos los miembros.
    private async Task<GroupView> ChangeAsync(Me me, Guid id, Action<Group> change, CancellationToken ct)
    {
        var changed = await unit.InTurnAsync(
            async () =>
            {
                var group = await access.GroupAsync(me, id, ct);
                change(group);
                await unit.SaveAsync(ct);
                return group;
            },
            ct
        );
        return await ViewAsync(me, changed, ct);
    }

    private async Task<GroupView> ViewAsync(Me me, Group group, CancellationToken ct) => (await ViewsAsync(me, [group], ct))[0];

    private async Task<IReadOnlyList<GroupView>> ViewsAsync(Me me, IReadOnlyList<Group> list, CancellationToken ct)
    {
        var aliases = await participants.AliasesAsync([.. list.SelectMany(g => g.Members).Select(m => m.ParticipantId).Distinct()], ct);
        return [.. list.Select(View)];

        GroupView View(Group g) =>
            new(g.Id, g.Name, g.Description, g.InviteCode, g.IsAdmin(me.Id), [.. g.Members.Select(Member).OrderBy(m => m.Person.Alias)]);
        MemberView Member(GroupMember m) => new(new(m.ParticipantId, aliases.Alias(m.ParticipantId)), m.Role, m.ParticipantId == me.Id);
    }
}
