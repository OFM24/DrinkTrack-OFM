using DrinkTrack.Domain.Common;
using DrinkTrack.Domain.Drinks;
using DrinkTrack.Domain.Rankings;

namespace DrinkTrack.Domain.Consumptions;

/// <summary>Lo que hace falta de una consumición para echar cuentas, sin cargar el agregado. Los totales incluyen la cantidad.</summary>
public sealed record ConsumptionFact(
    Guid Id,
    Guid ParticipantId,
    Guid DrinkId,
    Guid FormatId,
    string DrinkName,
    DrinkCategory Category,
    int Quantity,
    int Points,
    int VolumeMl,
    decimal StandardUnits,
    decimal Spent,
    DateTime ConsumedAt,
    LogicalNightDate Night,
    Guid? VenueId,
    Guid? EventId,
    Guid? RoundId
);

public static class Facts
{
    public static decimal Liters(this IEnumerable<ConsumptionFact> facts) => facts.Sum(f => f.VolumeMl) / 1000m;

    /// <summary>Lo que más se repite; a igualdad, lo más reciente.</summary>
    public static string? Favorite(this IEnumerable<ConsumptionFact> facts, Func<ConsumptionFact, string> what) =>
        facts
            .GroupBy(what)
            .OrderByDescending(g => g.Sum(f => f.Quantity))
            .ThenByDescending(g => g.Max(f => f.ConsumedAt))
            .ThenBy(g => g.Key)
            .FirstOrDefault()
            ?.Key;

    /// <summary>El local con más jornadas y, a igualdad, con más consumiciones.</summary>
    public static Guid? FavoriteVenue(this IEnumerable<ConsumptionFact> facts) =>
        facts
            .Where(f => f.VenueId is not null)
            .GroupBy(f => f.VenueId)
            .OrderByDescending(g => g.Select(f => f.Night).Distinct().Count())
            .ThenByDescending(g => g.Sum(f => f.Quantity))
            .ThenBy(g => g.Key)
            .FirstOrDefault()
            ?.Key;

    public static IEnumerable<Tally> Tally(this IEnumerable<ConsumptionFact> facts) =>
        facts
            .GroupBy(f => f.ParticipantId)
            .Select(g => new Tally(
                g.Key,
                g.Sum(f => f.Points),
                g.Sum(f => f.Quantity),
                g.Select(f => f.Night).Distinct().Count(),
                g.Max(f => f.ConsumedAt)
            ));
}
