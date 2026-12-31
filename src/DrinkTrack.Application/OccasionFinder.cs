using DrinkTrack.Domain.Common;
using DrinkTrack.Domain.Consumptions;
using DrinkTrack.Domain.Drinks;
using DrinkTrack.Domain.Events;
using DrinkTrack.Domain.Ports;

namespace DrinkTrack.Application;

/// <summary>Busca la bebida, el local y el evento de lo que se apunta, y que se puedan usar.</summary>
public class OccasionFinder(IDrinkRepository drinks, IVenueRepository venues, IEventRepository events, Access access)
{
    public async Task<Drink> DrinkAsync(Guid format, CancellationToken ct) =>
        await drinks.FindByFormatAsync(format, ct) ?? throw new NotFoundException("Ese formato no existe.");

    /// <param name="event">Null: el que esté en marcha, si hay alguno.</param>
    public async Task<Occasion> OccasionAsync(Me me, DateTime at, Guid? venue, Guid? @event, bool withoutEvent, CancellationToken ct)
    {
        var place = await UsableAsync(venue, ct);
        return new(at, place, withoutEvent ? null : await EventAsync(me, at, @event, ct));
    }

    /// <summary>La de algo ya apuntado. El local en el que estaba vale aunque se haya archivado después.</summary>
    public async Task<Occasion> CorrectedAsync(Consumption consumption, DateTime at, Guid? venue, CancellationToken ct)
    {
        var place = venue == consumption.VenueId ? venue : await UsableAsync(venue, ct);
        return new(at, place, consumption.EventId is { } e ? await events.FindAsync(e, ct) : null);
    }

    public async Task<bool> IsOpenAsync(Guid? venue, CancellationToken ct) =>
        venue is { } v && await venues.FindAsync(v, ct) is { ArchivedAt: null };

    private async Task<Guid?> UsableAsync(Guid? id, CancellationToken ct)
    {
        if (id is not { } venue)
            return null;
        var found = await venues.FindAsync(venue, ct) ?? throw new NotFoundException("El local no existe.");
        return found.ArchivedAt is null ? found.Id : throw new DomainException($"«{found.Name}» ya no está en la lista de locales.");
    }

    private async Task<DrinkingEvent?> EventAsync(Me me, DateTime at, Guid? id, CancellationToken ct)
    {
        if (id is not { } chosen)
            return DrinkingEvent.CountingFor(me.Id, at, await events.OpenOfAsync(me.Id, ct));
        var found = await access.EventAsync(me, chosen, ct);
        found.DemandCovers(me.Id, at);
        return found;
    }
}
