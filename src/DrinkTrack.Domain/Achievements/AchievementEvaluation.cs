using DrinkTrack.Domain.Common;
using DrinkTrack.Domain.Consumptions;
using DrinkTrack.Domain.Participants;

namespace DrinkTrack.Domain.Achievements;

/// <summary>Todo lo que miran las reglas sobre una persona.</summary>
public sealed record AchievementEvidence(
    IReadOnlyCollection<ConsumptionFact> Facts,
    int RoundsInvited,
    StreakInfo Weekends,
    bool HasBeenMayor,
    IReadOnlyCollection<Guid> EventsWon
);

public static class AchievementEvaluationService
{
    public const int LateHour = 4;

    /// <summary>Los que salen de lo que ha tomado. Todos se dan una sola vez.</summary>
    private static readonly string[] FromHistory =
    [
        AchievementCodes.First,
        AchievementCodes.Crawler,
        AchievementCodes.LastStanding,
        AchievementCodes.Sommelier,
        AchievementCodes.Regular,
        AchievementCodes.IronStreak,
        AchievementCodes.Explorer,
        AchievementCodes.Taster,
        AchievementCodes.Centurion,
    ];

    /// <summary>Si queda alguno que dependa de lo que ha tomado. Si no, se puede evaluar sin leer toda su historia, y sale lo mismo.</summary>
    public static bool NeedsHistory(IReadOnlySet<AchievementKey> owned) => FromHistory.Any(code => !owned.Contains(new(code)));

    /// <summary>Lo que se merece y aún no tiene. Llamarlo otra vez con lo ya concedido no da nada nuevo.</summary>
    public static IReadOnlyList<AchievementKey> Evaluate(AchievementEvidence e, IReadOnlySet<AchievementKey> owned, NightCalendar calendar)
    {
        var nights = e.Facts.GroupBy(f => f.Night).ToList();
        var once = new (string Code, bool Deserved)[]
        {
            (AchievementCodes.First, e.Facts.Count > 0),
            (AchievementCodes.Crawler, nights.Any(n => Venues(n) >= 3)),
            (
                AchievementCodes.LastStanding,
                e.Facts.Any(f => calendar.Local(f.ConsumedAt).Hour is >= LateHour and var hour && hour < calendar.CutoffHour)
            ),
            (AchievementCodes.Sommelier, nights.Any(n => n.Select(f => f.Category).Distinct().Count() >= 4)),
            (
                AchievementCodes.Regular,
                e.Facts.Where(f => f.VenueId is not null).GroupBy(f => f.VenueId).Any(v => v.Select(f => f.Night).Distinct().Count() >= 10)
            ),
            (AchievementCodes.Generous, e.RoundsInvited >= 5),
            (AchievementCodes.IronStreak, e.Weekends.Best >= 4),
            (AchievementCodes.Mayor, e.HasBeenMayor),
            (AchievementCodes.Explorer, Venues(e.Facts) >= 10),
            (AchievementCodes.Taster, e.Facts.Select(f => f.DrinkId).Distinct().Count() >= 10),
            (AchievementCodes.Centurion, e.Facts.Sum(f => f.Points) >= 100),
        };
        return
        [
            .. once.Where(r => r.Deserved)
                .Select(r => new AchievementKey(r.Code))
                .Concat(e.EventsWon.Distinct().Select(id => new AchievementKey(AchievementCodes.Mvp, id.ToString())))
                .Where(k => !owned.Contains(k)),
        ];
    }

    private static int Venues(IEnumerable<ConsumptionFact> facts) => facts.Select(f => f.VenueId).OfType<Guid>().Distinct().Count();
}
