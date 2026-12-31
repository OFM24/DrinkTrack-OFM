using DrinkTrack.Domain.Common;
using DrinkTrack.Domain.Consumptions;
using DrinkTrack.Domain.Ports;

namespace DrinkTrack.Application;

/// <param name="At">Null: ahora.</param>
/// <param name="EventId">Null: el evento activo en el que esté apuntado, si hay alguno.</param>
/// <param name="WithoutEvent">Que no cuente para ningún evento.</param>
/// <param name="Confirmed">Ha dicho que no es un doble toque.</param>
public sealed record ConsumptionData(
    Guid FormatId,
    int Quantity = 1,
    DateTime? At = null,
    Guid? VenueId = null,
    decimal? Price = null,
    Guid? EventId = null,
    bool WithoutEvent = false,
    bool Confirmed = false
);

public sealed record CorrectionData(int Quantity, DateTime At, Guid? VenueId = null, decimal? Price = null);

public sealed record RecordResult(ConsumptionView Consumption, IReadOnlyList<AchievementView> Unlocked, LimitView Limit);

/// <summary>Lo que apunta cada uno. Las respuestas se montan ya fuera del turno, para no hacer esperar a los demás.</summary>
public class ConsumptionLog(
    IConsumptionRepository consumptions,
    IRoundRepository rounds,
    OccasionFinder finder,
    ConsumptionViews views,
    UnlockedAchievements unlocked,
    Limits limits,
    IUnitOfWork unit,
    NightCalendar calendar,
    TimeProvider clock
)
{
    public async Task<RecordResult> RecordAsync(Me me, ConsumptionData data, CancellationToken ct = default)
    {
        var recorded = await unit.InTurnAsync(
            async () =>
            {
                var now = clock.Now();
                DoubleTapGuard.Check(await consumptions.LastRecordedAsync(me.Id, data.FormatId, ct), now, data.Confirmed);
                var drink = await finder.DrinkAsync(data.FormatId, ct);
                var occasion = await finder.OccasionAsync(me, data.At ?? now, data.VenueId, data.EventId, data.WithoutEvent, ct);
                var consumption = new Consumption(
                    me.Id,
                    new(drink, data.FormatId, data.Quantity, Money.Of(data.Price)),
                    occasion,
                    calendar,
                    now
                );
                consumptions.Add(consumption);
                await unit.SaveAsync(ct);
                return consumption;
            },
            ct
        );
        return new(await ViewAsync(me, recorded, ct), await unlocked.OfAsync(me.Id, ct), await limits.OfAsync(me.Id, ct));
    }

    /// <summary>«¡Yo también!»: la misma bebida, el mismo formato y el mismo local, ahora.</summary>
    public async Task<RecordResult> MeTooAsync(Me me, Guid id, bool confirmed, CancellationToken ct = default)
    {
        var other = await FindAsync(id, ct);
        var venue = await finder.IsOpenAsync(other.VenueId, ct) ? other.VenueId : null;
        return await RecordAsync(me, new(other.FormatId, VenueId: venue, Confirmed: confirmed), ct);
    }

    public async Task<ConsumptionView> CorrectAsync(Me me, Guid id, CorrectionData data, CancellationToken ct = default)
    {
        var corrected = await unit.InTurnAsync(
            async () =>
            {
                var consumption = await FindAsync(id, ct);
                var occasion = await finder.CorrectedAsync(consumption, data.At, data.VenueId, ct);
                consumption.Correct(me.Id, data.Quantity, Money.Of(data.Price), occasion, calendar, clock.Now());
                await unit.SaveAsync(ct);
                return consumption;
            },
            ct
        );
        return await ViewAsync(me, corrected, ct);
    }

    public Task DeleteAsync(Me me, Guid id, CancellationToken ct = default) =>
        unit.InTurnAsync(
            async () =>
            {
                var consumption = await FindAsync(id, ct);
                consumption.Delete(me.Id);
                if (consumption.RoundId is { } r && await rounds.FindAsync(r, ct) is { } round && round.Drop(id))
                    rounds.Remove(round);
                consumptions.Remove(consumption);
                await unit.SaveAsync(ct);
            },
            ct
        );

    public async Task<ConsumptionView> ReactAsync(Me me, Guid id, ReactionType? type, CancellationToken ct = default)
    {
        var consumption = await FindAsync(id, ct);
        consumption.React(me.Id, type);
        await unit.SaveAsync(ct);
        return await ViewAsync(me, consumption, ct);
    }

    private async Task<Consumption> FindAsync(Guid id, CancellationToken ct) =>
        await consumptions.FindAsync(id, ct) ?? throw new NotFoundException("Esa consumición ya no existe.");

    private async Task<ConsumptionView> ViewAsync(Me me, Consumption consumption, CancellationToken ct) =>
        (await views.OfAsync(me, [consumption], ct))[0];
}
