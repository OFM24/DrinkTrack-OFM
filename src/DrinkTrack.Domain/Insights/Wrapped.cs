using DrinkTrack.Domain.Common;
using DrinkTrack.Domain.Consumptions;

namespace DrinkTrack.Domain.Insights;

public sealed record Companion(Guid ParticipantId, int Nights);

/// <param name="Spent">Lo que se anotó: precios de lo propio y coste de las rondas pagadas.</param>
public sealed record WrappedSummary(
    int Points,
    int Drinks,
    int Nights,
    decimal Liters,
    decimal StandardUnits,
    decimal Spent,
    string? TopDrink,
    int TopDrinkCount,
    Guid? TopVenueId,
    Companion? BestCompanion,
    IReadOnlyList<int> DrinksByMonth
);

public static class WrappedSummaryService
{
    /// <summary>De un mes o, sin él, del año entero.</summary>
    public static NightRange RangeOf(int year, int? month)
    {
        if (year is < 2000 or > 2100 || month is < 1 or > 12)
            throw new DomainException("Ese periodo no es válido.");
        var from = new DateOnly(year, month ?? 1, 1);
        return new(from, (month is null ? from.AddYears(1) : from.AddMonths(1)).AddDays(-1));
    }

    /// <param name="companions">Lo que tomaron otros en las mismas noches.</param>
    public static WrappedSummary Of(IReadOnlyCollection<ConsumptionFact> mine, IEnumerable<ConsumptionFact> companions, decimal roundsPaid)
    {
        var top = mine.Favorite(f => f.DrinkName);
        var best = companions
            .GroupBy(f => f.ParticipantId)
            .Select(g => new Companion(g.Key, HeadToHeadComparisonService.SharedNights(mine, g)))
            .Where(c => c.Nights > 0)
            .OrderByDescending(c => c.Nights)
            .ThenBy(c => c.ParticipantId)
            .FirstOrDefault();
        return new(
            mine.Sum(f => f.Points),
            mine.Sum(f => f.Quantity),
            mine.Select(f => f.Night).Distinct().Count(),
            mine.Liters(),
            mine.Sum(f => f.StandardUnits),
            mine.Sum(f => f.Spent) + roundsPaid,
            top,
            mine.Where(f => f.DrinkName == top).Sum(f => f.Quantity),
            mine.FavoriteVenue(),
            best,
            [.. Enumerable.Range(1, 12).Select(m => mine.Where(f => f.Night.Value.Month == m).Sum(f => f.Quantity))]
        );
    }
}
