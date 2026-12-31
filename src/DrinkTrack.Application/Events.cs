using DrinkTrack.Domain.Common;
using DrinkTrack.Domain.Events;
using DrinkTrack.Domain.Ports;

namespace DrinkTrack.Application;

public sealed record EventData(string Name, DateTime StartsAt, DateTime EndsAt, Guid? GroupId = null);

public class Events(
    IEventRepository events,
    IGroupRepository groups,
    IConsumptionRepository consumptions,
    Access access,
    EventViews views,
    IUnitOfWork unit,
    NightCalendar calendar,
    TimeProvider clock
)
{
    public async Task<IReadOnlyList<EventView>> ListAsync(Me me, CancellationToken ct = default)
    {
        var mine = await groups.OfAsync(me.Id, ct);
        return await views.OfAsync(me, await events.VisibleAsync([.. mine.Select(g => g.Id)], 50, ct), ct);
    }

    public async Task<EventView> GetAsync(Me me, Guid id, CancellationToken ct = default) =>
        await ViewAsync(me, await access.EventAsync(me, id, ct), ct);

    // En su turno: el grupo no puede borrarse, ni quien lo crea salir de él, entre que se mira y se guarda.
    public async Task<EventView> CreateAsync(Me me, EventData data, CancellationToken ct = default)
    {
        var created = await unit.InTurnAsync(
            async () =>
            {
                if (data.GroupId is { } group)
                    await access.GroupAsync(me, group, ct);
                var party = new DrinkingEvent(me.Id, data.GroupId, data.Name, data.StartsAt, data.EndsAt, clock.Now());
                events.Add(party);
                await unit.SaveAsync(ct);
                return party;
            },
            ct
        );
        return await ViewAsync(me, created, ct);
    }

    public Task<EventView> EditAsync(Me me, Guid id, EventData data, CancellationToken ct = default) =>
        ChangeAsync(me, id, (e, admin) => e.Edit(me.Id, admin, data.Name, data.StartsAt, data.EndsAt, clock.Now()), ct);

    public Task<EventView> JoinAsync(Me me, Guid id, CancellationToken ct = default) =>
        ChangeAsync(me, id, (e, _) => e.Join(me.Id, clock.Now()), ct);

    public Task<EventView> LeaveAsync(Me me, Guid id, CancellationToken ct = default) => ChangeAsync(me, id, (e, _) => e.Leave(me.Id), ct);

    public Task<EventView> CloseAsync(Me me, Guid id, CancellationToken ct = default) =>
        ChangeAsync(
            me,
            id,
            async (e, admin) => e.Close(me.Id, admin, await consumptions.FactsAsync(new(EventId: id), ct), calendar, clock.Now()),
            ct
        );

    private Task<EventView> ChangeAsync(Me me, Guid id, Action<DrinkingEvent, bool> change, CancellationToken ct) =>
        ChangeAsync(
            me,
            id,
            (e, admin) =>
            {
                change(e, admin);
                return Task.CompletedTask;
            },
            ct
        );

    // En su turno: mientras se cierra no puede colarse otra consumición.
    private async Task<EventView> ChangeAsync(Me me, Guid id, Func<DrinkingEvent, bool, Task> change, CancellationToken ct)
    {
        var changed = await unit.InTurnAsync(
            async () =>
            {
                var found = await access.EventAsync(me, id, ct);
                await change(found, found.GroupId is { } g && (await access.GroupAsync(me, g, ct)).IsAdmin(me.Id));
                await unit.SaveAsync(ct);
                return found;
            },
            ct
        );
        return await ViewAsync(me, changed, ct);
    }

    private async Task<EventView> ViewAsync(Me me, DrinkingEvent party, CancellationToken ct) => (await views.OfAsync(me, [party], ct))[0];
}
