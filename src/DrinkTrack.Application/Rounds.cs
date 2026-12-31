using DrinkTrack.Domain.Common;
using DrinkTrack.Domain.Consumptions;
using DrinkTrack.Domain.Ports;
using DrinkTrack.Domain.Rounds;

namespace DrinkTrack.Application;

public sealed record RoundData(
    Guid FormatId,
    IReadOnlyList<Guid> People,
    Guid? GroupId = null,
    Guid? VenueId = null,
    Guid? EventId = null,
    decimal? TotalCost = null,
    bool Confirmed = false
);

public sealed record RoundResult(Guid Id, IReadOnlyList<ConsumptionView> Consumptions, IReadOnlyList<AchievementView> Unlocked);

/// <summary>Invitar a una ronda y anularla. La cuenta de quién debe a quién la lleva <see cref="Groups"/>.</summary>
public class Rounds(
    IRoundRepository rounds,
    IConsumptionRepository consumptions,
    OccasionFinder finder,
    Access access,
    ConsumptionViews views,
    UnlockedAchievements unlocked,
    IUnitOfWork unit,
    NightCalendar calendar,
    TimeProvider clock
)
{
    public async Task<RoundResult> InviteAsync(Me me, RoundData data, CancellationToken ct = default)
    {
        var (invited, created) = await unit.InTurnAsync(
            async () =>
            {
                var now = clock.Now();
                DoubleTapGuard.Check(await rounds.LastRecordedAsync(me.Id, data.FormatId, ct), now, data.Confirmed);
                var drink = await finder.DrinkAsync(data.FormatId, ct);
                var occasion = await finder.OccasionAsync(me, now, data.VenueId, data.EventId, withoutEvent: false, ct);
                var allowed = await access.GuestsAsync(me, await access.ScopeAsync(me, data.GroupId, data.EventId, ct), occasion.Event, ct);
                var invitation = new Invitation(drink, data.FormatId, data.People, allowed, data.GroupId, Money.Of(data.TotalCost));
                var (round, consumed) = Round.Invite(me.Id, invitation, occasion, calendar, now);
                rounds.Add(round);
                foreach (var consumption in consumed)
                    consumptions.Add(consumption);
                await unit.SaveAsync(ct);
                return (round, consumed);
            },
            ct
        );
        return new(invited.Id, await views.OfAsync(me, created, ct), await unlocked.OfAsync(me.Id, ct));
    }

    public Task CancelAsync(Me me, Guid id, CancellationToken ct = default) =>
        unit.InTurnAsync(
            async () =>
            {
                var round = await rounds.FindAsync(id, ct) ?? throw new NotFoundException("La ronda no existe.");
                var served = await consumptions.OfRoundAsync(id, ct);
                round.Cancel(me.Id, served, clock.Now());
                foreach (var consumption in served)
                    consumptions.Remove(consumption);
                rounds.Remove(round);
                await unit.SaveAsync(ct);
            },
            ct
        );
}
