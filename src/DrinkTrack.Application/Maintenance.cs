using DrinkTrack.Domain.Common;
using DrinkTrack.Domain.Ports;

namespace DrinkTrack.Application;

/// <summary>Lo que pasa solo con el tiempo: los eventos terminan y los puntos de un local caducan.</summary>
public class Maintenance(IEventRepository events, IMayoraltyRepository mayoralties, IConsumptionRepository consumptions, MayorKeeper mayors, IUnitOfWork unit, NightCalendar calendar, TimeProvider clock)
{
    /// <summary>Se puede repetir, y a la vez desde dos instancias: el segundo ya los encuentra cerrados.</summary>
    public Task<int> CloseExpiredEventsAsync(CancellationToken ct = default) => unit.InTurnAsync(async () =>
    {
        var expired = await events.ExpiredAsync(clock.Now(), ct);
        foreach (var e in expired) e.Expire(await consumptions.FactsAsync(new(EventId: e.Id), ct), calendar, clock.Now());
        await unit.SaveAsync(ct);
        return expired.Count;
    }, ct);

    public Task RefreshMayorsAsync(CancellationToken ct = default) => unit.InTurnAsync(async () =>
    {
        foreach (var mayor in await mayoralties.CurrentAsync(ct)) await mayors.RefreshAsync(mayor.VenueId, ct);
        await unit.SaveAsync(ct);
        return true;
    }, ct);
}
