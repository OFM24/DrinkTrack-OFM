using DrinkTrack.Domain.Common;
using DrinkTrack.Domain.Consumptions;
using DrinkTrack.Domain.Drinks;
using DrinkTrack.Domain.Rounds;

namespace DrinkTrack.Domain.Insights;

public sealed record Side(
    Guid ParticipantId,
    int Points,
    int Drinks,
    int Nights,
    decimal StandardUnits,
    string? FavoriteDrink,
    DrinkCategory? TopCategory,
    int RoundsPaidToOther,
    int EventsWon
);

public sealed record HeadToHead(Side One, Side Other, int SharedNights, IReadOnlyList<Guid> SharedVenues);

public static class HeadToHeadComparisonService
{
    /// <param name="rounds">Las rondas en las que uno invitó al otro.</param>
    public static HeadToHead Compare(
        Guid one,
        Guid other,
        IReadOnlyCollection<ConsumptionFact> facts,
        IReadOnlyCollection<RoundFact> rounds,
        IReadOnlyDictionary<Guid, int> eventsWon
    )
    {
        if (one == other)
            throw new DomainException("Elige a otra persona para compararte.");
        var (a, b) = (facts.Where(f => f.ParticipantId == one).ToList(), facts.Where(f => f.ParticipantId == other).ToList());
        return new(
            Of(one, other, a),
            Of(other, one, b),
            SharedNights(a, b),
            [.. a.Where(f => f.VenueId is not null).Select(f => f.VenueId!.Value).Intersect(b.Select(f => f.VenueId).OfType<Guid>())]
        );

        Side Of(Guid me, Guid rival, List<ConsumptionFact> mine) =>
            new(
                me,
                mine.Sum(f => f.Points),
                mine.Sum(f => f.Quantity),
                mine.Select(f => f.Night).Distinct().Count(),
                mine.Sum(f => f.StandardUnits),
                mine.Favorite(f => f.DrinkName),
                mine.GroupBy(f => f.Category).OrderByDescending(g => g.Sum(f => f.Quantity)).ThenBy(g => g.Key).FirstOrDefault()?.Key,
                rounds.Count(r => r.InvitedBy == me && r.Recipients.Contains(rival)),
                eventsWon.GetValueOrDefault(me)
            );
    }

    /// <summary>Compartir noche es coincidir en el mismo local o en el mismo evento, no solo salir el mismo día.</summary>
    public static int SharedNights(IEnumerable<ConsumptionFact> one, IEnumerable<ConsumptionFact> other)
    {
        static IEnumerable<(LogicalNightDate Night, Guid Place)> Places(IEnumerable<ConsumptionFact> facts) =>
            facts.SelectMany(f => new[] { f.VenueId, f.EventId, f.RoundId }.OfType<Guid>().Select(place => (f.Night, place)));
        return Places(one).Intersect(Places(other)).Select(p => p.Night).Distinct().Count();
    }
}
