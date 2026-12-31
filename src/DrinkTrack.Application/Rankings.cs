using DrinkTrack.Domain.Common;
using DrinkTrack.Domain.Drinks;
using DrinkTrack.Domain.Ports;
using DrinkTrack.Domain.Rankings;

namespace DrinkTrack.Application;

public sealed record RankingRow(
    int Position,
    PersonView Person,
    bool IsMe,
    int Points,
    int Drinks,
    int Nights,
    string? FavoriteDrink,
    int Gap
);

public class Rankings(
    IConsumptionRepository consumptions,
    IParticipantRepository participants,
    Access access,
    NightCalendar calendar,
    TimeProvider clock
)
{
    /// <summary>El de un evento lo cuenta entero, sin mirar el periodo.</summary>
    public async Task<IReadOnlyList<RankingRow>> GetAsync(
        Me me,
        TimePeriod period,
        Guid? group,
        Guid? @event,
        DrinkCategory? category,
        CancellationToken ct = default
    )
    {
        var scope = await access.ScopeAsync(me, group, @event, ct);
        return await RowsAsync(
            me,
            new(scope.Participants, scope.Event is null ? calendar.RangeOf(period, clock.Now()) : null, null, @event, category),
            ct
        );
    }

    internal async Task<IReadOnlyList<RankingRow>> RowsAsync(Me me, FactFilter filter, CancellationToken ct)
    {
        var standings = RankingDomainService.Rank(await consumptions.TallyAsync(filter, ct));
        var (aliases, favorites) = (
            await participants.AliasesAsync([.. standings.Select(s => s.Tally.ParticipantId)], ct),
            await consumptions.FavoritesAsync(filter, ct)
        );
        return
        [
            .. standings.Select(s => new RankingRow(
                s.Position,
                new(s.Tally.ParticipantId, aliases.Alias(s.Tally.ParticipantId)),
                s.Tally.ParticipantId == me.Id,
                s.Tally.Points,
                s.Tally.Drinks,
                s.Tally.Nights,
                favorites.GetValueOrDefault(s.Tally.ParticipantId),
                s.Gap
            )),
        ];
    }
}
