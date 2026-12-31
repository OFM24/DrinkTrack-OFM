namespace DrinkTrack.Domain.Consumptions;

public sealed record QuickSuggestion(IReadOnlyList<Guid> FormatIds, Guid? VenueId, ConsumptionFact? Last);

public static class QuickSuggestionService
{
    /// <summary>La última ya tiene su propio botón: quitándola quedan cuatro.</summary>
    public const int Count = 5;
    public const int HabitDays = 60;
    public static readonly TimeSpan VenueMemory = TimeSpan.FromHours(2);

    /// <param name="recent">Lo que ha tomado la persona, en cualquier orden.</param>
    /// <param name="popular">Con qué rellenar mientras no hay costumbre.</param>
    public static QuickSuggestion Suggest(
        IReadOnlyCollection<ConsumptionFact> recent,
        IEnumerable<Guid> popular,
        IReadOnlySet<Guid> available,
        DateTime nowUtc
    )
    {
        var last = recent.MaxBy(f => (f.ConsumedAt, f.Id));
        var habits = recent
            .Where(f => f.ConsumedAt >= nowUtc.AddDays(-HabitDays))
            .GroupBy(f => f.FormatId)
            .OrderByDescending(g => g.Sum(f => f.Quantity))
            .ThenByDescending(g => g.Max(f => f.ConsumedAt))
            .Select(g => g.Key);
        return new(
            [.. habits.Concat(popular).Where(available.Contains).Distinct().Take(Count)],
            last is not null && nowUtc - last.ConsumedAt < VenueMemory ? last.VenueId : null,
            last
        );
    }
}
