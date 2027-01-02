using DrinkTrack.Application.Ports;
using DrinkTrack.Domain.Common;
using DrinkTrack.Domain.Ports;

namespace DrinkTrack.Application;

/// <summary>Lo que pasa solo con el tiempo: los eventos terminan y los puntos de un local caducan.</summary>
public class Maintenance(
    IEventRepository events,
    IMayoraltyRepository mayoralties,
    IConsumptionRepository consumptions,
    MayorKeeper mayors,
    IDiscardedPhotoRepository discarded,
    IPhotoStorage photos,
    IUnitOfWork unit,
    NightCalendar calendar,
    TimeProvider clock
)
{
    /// <summary>Se puede repetir, y a la vez desde dos instancias: el segundo ya los encuentra cerrados.</summary>
    public Task<int> CloseExpiredEventsAsync(CancellationToken ct = default) =>
        unit.InTurnAsync(
            async () =>
            {
                var expired = await events.ExpiredAsync(clock.Now(), ct);
                foreach (var e in expired)
                    e.Expire(await consumptions.FactsAsync(new(EventId: e.Id), ct), calendar, clock.Now());
                await unit.SaveAsync(ct);
                return expired.Count;
            },
            ct
        );

    /// <summary>Una a una: si el almacén deja de responder a mitad, las que faltan esperan a la próxima vez.</summary>
    public async Task DeletePhotosAsync(CancellationToken ct = default)
    {
        if (!photos.IsAvailable)
            return;
        foreach (var photo in await discarded.DueAsync(clock.Now(), 100, ct))
        {
            await photos.DeleteAsync(photo, ct);
            await discarded.RemoveAsync(photo, ct);
        }
    }

    /// <summary>Un turno por local: con todos en el mismo, nadie podría apuntar nada hasta acabar con el último.</summary>
    public async Task RefreshMayorsAsync(CancellationToken ct = default)
    {
        foreach (var mayor in await mayoralties.CurrentAsync(ct))
            await unit.InTurnAsync(
                async () =>
                {
                    await mayors.RefreshAsync(mayor.VenueId, ct);
                    await unit.SaveAsync(ct);
                },
                ct
            );
    }
}
