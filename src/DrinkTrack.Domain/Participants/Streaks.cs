using DrinkTrack.Domain.Common;

namespace DrinkTrack.Domain.Participants;

public sealed record StreakInfo(int Current, int Best)
{
    public static readonly StreakInfo None = new(0, 0);
}

public static class StreakCalculatorService
{
    /// <summary>Jornadas seguidas. Sigue viva hasta que acaba la de hoy sin apuntar nada.</summary>
    public static StreakInfo Daily(IEnumerable<LogicalNightDate> nights, LogicalNightDate today) =>
        Count(nights.Select(n => n.Value), today.Value, 1);

    /// <summary>Fines de semana seguidos con alguna consumición la noche del viernes, el sábado o el domingo.</summary>
    public static StreakInfo Weekends(IEnumerable<LogicalNightDate> nights, LogicalNightDate today)
    {
        var last = today.Weekend ?? today.Value.AddDays(-(((int)today.Value.DayOfWeek + 2) % 7)); // Entre semana, el viernes anterior.
        return Count(nights.Select(n => n.Weekend).OfType<DateOnly>(), last, 7);
    }

    private static StreakInfo Count(IEnumerable<DateOnly> dates, DateOnly last, int step)
    {
        int run = 0,
            best = 0;
        DateOnly? previous = null;
        foreach (var date in dates.Where(d => d <= last).Distinct().Order())
        {
            run = previous?.AddDays(step) == date ? run + 1 : 1;
            (best, previous) = (Math.Max(best, run), date);
        }
        return new(previous is { } p && p.AddDays(step) >= last ? run : 0, best);
    }
}
