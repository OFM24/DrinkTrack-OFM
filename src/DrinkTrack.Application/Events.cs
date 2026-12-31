using DrinkTrack.Domain.Common;
using DrinkTrack.Domain.Events;
using DrinkTrack.Domain.Ports;

namespace DrinkTrack.Application;

public sealed record EventData(string Name, DateTime StartsAt, DateTime EndsAt, Guid? GroupId = null);
public sealed record SummaryView(PersonView? Mvp, int MvpPoints, int Participants, int Drinks, decimal Liters, decimal StandardUnits, string? StarDrink, int? PeakHour, string? TopVenue);
public sealed record EventView(Guid Id, string Name, Guid? GroupId, string? GroupName, EventStatus Status, DateTime StartsAt, DateTime EndsAt, DateTime? ClosedAt, bool Joined, bool CanManage, IReadOnlyList<PersonView> Participants, SummaryView? Summary);

public class Events(IEventRepository events, IGroupRepository groups, IParticipantRepository participants, IVenueRepository venues, IConsumptionRepository consumptions, Access access, IUnitOfWork unit, NightCalendar calendar, TimeProvider clock)
{
    public async Task<IReadOnlyList<EventView>> ListAsync(Me me, CancellationToken ct = default) =>
        await ViewsAsync(me, await events.VisibleAsync([.. (await groups.OfAsync(me.Id, ct)).Select(g => g.Id)], 50, ct), ct);

    public async Task<EventView> GetAsync(Me me, Guid id, CancellationToken ct = default) => (await ViewsAsync(me, [await access.EventAsync(me, id, ct)], ct))[0];

    // En su turno: el grupo no puede borrarse, ni quien lo crea salir de él, entre que se mira y se guarda.
    public Task<EventView> CreateAsync(Me me, EventData data, CancellationToken ct = default) => unit.InTurnAsync(async () =>
    {
        if (data.GroupId is { } group) await access.GroupAsync(me, group, ct);
        var created = new DrinkingEvent(me.Id, data.GroupId, data.Name, data.StartsAt, data.EndsAt, clock.Now());
        events.Add(created);
        await unit.SaveAsync(ct);
        return (await ViewsAsync(me, [created], ct))[0];
    }, ct);

    public Task<EventView> EditAsync(Me me, Guid id, EventData data, CancellationToken ct = default) => ChangeAsync(me, id, (e, admin) => { e.Edit(me.Id, admin, data.Name, data.StartsAt, data.EndsAt, clock.Now()); return Task.CompletedTask; }, ct);
    public Task<EventView> JoinAsync(Me me, Guid id, CancellationToken ct = default) => ChangeAsync(me, id, (e, _) => { e.Join(me.Id, clock.Now()); return Task.CompletedTask; }, ct);
    public Task<EventView> LeaveAsync(Me me, Guid id, CancellationToken ct = default) => ChangeAsync(me, id, (e, _) => { e.Leave(me.Id); return Task.CompletedTask; }, ct);
    public Task<EventView> CloseAsync(Me me, Guid id, CancellationToken ct = default) =>
        ChangeAsync(me, id, async (e, admin) => e.Close(me.Id, admin, await consumptions.FactsAsync(new(EventId: id), ct), calendar, clock.Now()), ct);

    // En su turno: mientras se cierra no puede colarse otra consumición.
    private async Task<EventView> ChangeAsync(Me me, Guid id, Func<DrinkingEvent, bool, Task> change, CancellationToken ct) => await unit.InTurnAsync(async () =>
    {
        var found = await access.EventAsync(me, id, ct);
        await change(found, found.GroupId is { } g && (await access.GroupAsync(me, g, ct)).IsAdmin(me.Id));
        await unit.SaveAsync(ct);
        return (await ViewsAsync(me, [found], ct))[0];
    }, ct);

    private async Task<IReadOnlyList<EventView>> ViewsAsync(Me me, IReadOnlyList<DrinkingEvent> list, CancellationToken ct)
    {
        var now = clock.Now();
        var mine = (await groups.OfAsync(me.Id, ct)).ToDictionary(g => g.Id);
        var aliases = await participants.AliasesAsync([.. list.SelectMany(e => e.Participants.Select(p => p.ParticipantId).Append(e.Summary?.MvpId ?? Guid.Empty)).Distinct()], ct);
        var places = await venues.GetAsync([.. list.Select(e => e.Summary?.TopVenueId).OfType<Guid>().Distinct()], ct);
        return [.. list.Select(e => new EventView(e.Id, e.Name, e.GroupId, e.GroupId is { } g ? mine[g].Name : null, e.StatusAt(now), e.StartsAt, e.EndsAt, e.ClosedAt, e.Has(me.Id),
            e.CreatedBy == me.Id || e.GroupId is { } own && mine[own].IsAdmin(me.Id), [.. e.Participants.Select(p => new PersonView(p.ParticipantId, aliases.Alias(p.ParticipantId))).OrderBy(p => p.Alias)],
            e.Summary is not { } s ? null : new(s.MvpId is { } mvp ? new(mvp, aliases.Alias(mvp)) : null, s.MvpPoints, s.Participants, s.Drinks, s.Liters, s.StandardUnits, s.StarDrink, s.PeakHour,
                s.TopVenueId is { } v && places.TryGetValue(v, out var place) ? place.NameFor(me.Id) : null)))];
    }
}
