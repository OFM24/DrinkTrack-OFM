using DrinkTrack.Domain.Common;
using DrinkTrack.Domain.Participants;
using DrinkTrack.Domain.Ports;

namespace DrinkTrack.Application;

/// <param name="Level">Null si no se ha puesto ningún aviso.</param>
public sealed record LimitView(decimal Units, decimal Spent, decimal? UnitsLimit, decimal? Budget, LimitPeriod Period, LimitLevel? Level);

/// <summary>Cómo va cada uno con el aviso que se ha puesto.</summary>
public class Limits(
    IParticipantRepository participants,
    IConsumptionRepository consumptions,
    IRoundRepository rounds,
    NightCalendar calendar,
    TimeProvider clock
)
{
    public async Task<LimitView> OfAsync(Guid participant, CancellationToken ct = default)
    {
        var limits = (await participants.GetAsync(participant, ct)).Limits;
        var range = calendar.RangeOf(limits.Period == LimitPeriod.Week ? TimePeriod.Week : TimePeriod.Tonight, clock.Now());
        var facts = await consumptions.FactsAsync(new([participant], range), ct);
        var units = facts.Sum(f => f.StandardUnits);
        var spent = facts.Sum(f => f.Spent) + await rounds.PaidAsync(participant, range, ct);
        return new(units, spent, limits.Units, limits.Budget, limits.Period, PersonalLimitsService.Check(limits, units, spent));
    }
}
