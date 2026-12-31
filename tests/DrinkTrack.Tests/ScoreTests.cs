using DrinkTrack.Domain.Achievements;
using DrinkTrack.Domain.Common;
using DrinkTrack.Domain.Consumptions;
using DrinkTrack.Domain.Drinks;
using DrinkTrack.Domain.Insights;
using DrinkTrack.Domain.Participants;
using DrinkTrack.Domain.Rankings;
using DrinkTrack.Domain.Rounds;
using DrinkTrack.Domain.Venues;
using static DrinkTrack.Tests.Make;

namespace DrinkTrack.Tests;

public class ScoreTests
{
    private static Tally T(Guid who, int points, int drinks = 1, int nights = 1, int hour = 0) =>
        new(who, points, drinks, nights, Now.AddHours(hour));

    [Fact]
    public void El_ranking_desempata_siempre_igual()
    {
        Assert.Equal(
            [(1, Luis, 0), (2, Ana, 4), (3, Eva, 1)],
            RankingDomainService.Rank([T(Eva, 5), T(Ana, 6), T(Luis, 10)]).Select(s => (s.Position, s.Tally.ParticipantId, s.Gap))
        );
        Assert.Equal(Luis, First(T(Ana, 6, drinks: 3), T(Luis, 6, drinks: 2))); // Con menos consumiciones.
        Assert.Equal(Luis, First(T(Ana, 6, 2, nights: 1), T(Luis, 6, 2, nights: 2))); // En más jornadas.
        Assert.Equal(Luis, First(T(Ana, 6, hour: 1), T(Luis, 6, hour: 0))); // Quien llegó antes.
        Assert.Equal(First(T(Ana, 6), T(Luis, 6)), First(T(Luis, 6), T(Ana, 6)));
        Assert.Empty(RankingDomainService.Rank([]));

        static Guid First(params Tally[] tallies) => RankingDomainService.Rank(tallies)[0].Tally.ParticipantId;
    }

    [Fact]
    public void Al_alcalde_hay_que_superarlo()
    {
        Assert.Null(VenueMayorService.Elect([], Ana));
        Assert.Equal(Ana, VenueMayorService.Elect([T(Ana, 5, 9), T(Luis, 5, 1)], Ana)!.ParticipantId);
        Assert.Equal(Luis, VenueMayorService.Elect([T(Ana, 5), T(Luis, 6)], Ana)!.ParticipantId);
        Assert.Equal(Luis, VenueMayorService.Elect([T(Luis, 1)], Ana)!.ParticipantId); // Los puntos de Ana han caducado.
        Assert.Equal([new VenueMayorChanged(Bar, Luis, Ana)], new Mayoralty(Bar, Luis, 6, Ana, Now).PullEvents());
    }

    [Fact]
    public void El_cambio_de_lider_se_avisa_una_vez()
    {
        var leadership = new RankingLeadership(null, new(2026, 12, 1), Ana);
        leadership.Update(Ana);
        Assert.Empty(leadership.PullEvents());
        leadership.Update(Luis);
        Assert.Equal([new RankingLeaderChanged(null, Luis, Ana)], leadership.PullEvents());
    }

    private static IReadOnlyList<string> Won(IEnumerable<ConsumptionFact> facts, int rounds = 0, int weekends = 0, bool mayor = false) =>
        [
            .. AchievementEvaluationService
                .Evaluate(new([.. facts], rounds, new(0, weekends), mayor, []), new HashSet<AchievementKey>(), Calendar)
                .Select(k => k.Code)
                .Where(c => c != AchievementCodes.First),
        ];

    [Fact]
    public void Reglas_de_los_logros()
    {
        Assert.Empty(
            AchievementEvaluationService.Evaluate(new([], 0, StreakInfo.None, false, []), new HashSet<AchievementKey>(), Calendar)
        );
        Assert.Equal([AchievementCodes.Crawler], Won([Fact(venue: Bar), Fact(venue: Pub), Fact(venue: Pena)]));
        Assert.Empty(Won([Fact(venue: Bar), Fact(venue: Pub), Fact(venue: Pena, at: Now.AddDays(-1))])); // En noches distintas no.
        Assert.Equal([AchievementCodes.LastStanding], Won([Fact(at: Utc(2026, 12, 12, 3, 0))])); // 04:00
        Assert.Empty(Won([Fact(at: Utc(2026, 12, 12, 2, 59))]));
        Assert.Empty(Won([Fact(at: Utc(2026, 12, 12, 5, 0))])); // 06:00: madrugar no es trasnochar.
        Assert.Equal(
            [AchievementCodes.Sommelier],
            Won([
                Fact(category: DrinkCategory.Beer),
                Fact(category: DrinkCategory.Wine),
                Fact(category: DrinkCategory.Shot),
                Fact(category: DrinkCategory.Mixed),
            ])
        );
        Assert.Equal([AchievementCodes.Regular], Won(Enumerable.Range(0, 10).Select(i => Fact(at: Now.AddDays(-i), venue: Bar))));
        Assert.Empty(Won(Enumerable.Range(0, 20).Select(i => Fact(at: Now.AddDays(-i % 9), venue: Bar))));
        Assert.Equal([AchievementCodes.Explorer], Won(Enumerable.Range(0, 10).Select(i => Fact(at: Now.AddDays(-i), venue: Id(200 + i)))));
        Assert.Equal([AchievementCodes.Taster], Won(Enumerable.Range(1, 10).Select(i => Fact(drink: new string('x', i)))));
        Assert.Equal([AchievementCodes.Centurion], Won([Fact(points: 100)]));
        Assert.Equal([AchievementCodes.Generous, AchievementCodes.IronStreak, AchievementCodes.Mayor], Won([Fact()], 5, 4, true));
        Assert.Empty(Won([Fact(points: 99)], 4, 3));
    }

    [Fact]
    public void Un_logro_no_se_da_dos_veces_salvo_el_MVP_de_otro_evento()
    {
        var evidence = new AchievementEvidence([Fact()], 0, StreakInfo.None, false, [Id(1), Id(1)]);
        var first = AchievementEvaluationService.Evaluate(evidence, new HashSet<AchievementKey>(), Calendar);
        Assert.Equal([new(AchievementCodes.First), new(AchievementCodes.Mvp, Id(1).ToString())], first);
        Assert.Empty(AchievementEvaluationService.Evaluate(evidence, first.ToHashSet(), Calendar));
        Assert.Equal(
            [new(AchievementCodes.Mvp, Id(2).ToString())],
            AchievementEvaluationService.Evaluate(evidence with { EventsWon = [Id(2)] }, first.ToHashSet(), Calendar)
        );
    }

    [Fact]
    public void Sin_logros_pendientes_de_la_historia_sale_lo_mismo_sin_leerla()
    {
        // Una historia que los merece todos: así, si se añade uno y no se dice que sale de ella, falla.
        var facts = Enumerable
            .Range(0, 40)
            .SelectMany(day =>
                Enumerable
                    .Range(0, 4)
                    .Select(i =>
                        Fact(
                            at: Now.AddDays(-day).AddHours(i * 2),
                            venue: Id(100 + i + day % 10),
                            points: 5,
                            drink: new string('x', 1 + i + day % 10),
                            category: (DrinkCategory)i
                        )
                    )
            )
            .ToList();
        var evidence = new AchievementEvidence(facts, 5, new(4, 4), true, [Id(1)]);
        var all = AchievementEvaluationService.Evaluate(evidence, new HashSet<AchievementKey>(), Calendar).ToHashSet();
        Assert.Equal(12, all.Count);
        var withoutHistory = evidence with { Facts = [], Weekends = StreakInfo.None };
        foreach (var pending in all)
        {
            var owned = all.Except([pending]).ToHashSet();
            Assert.Equal([pending], AchievementEvaluationService.Evaluate(evidence, owned, Calendar));
            if (!AchievementEvaluationService.NeedsHistory(owned))
                Assert.Equal([pending], AchievementEvaluationService.Evaluate(withoutHistory, owned, Calendar));
        }
        Assert.False(AchievementEvaluationService.NeedsHistory(all));
        Assert.True(AchievementEvaluationService.NeedsHistory(new HashSet<AchievementKey>()));
    }

    [Fact]
    public void Cara_a_cara()
    {
        ConsumptionFact[] facts =
        [
            Fact(Ana, venue: Bar, points: 5),
            Fact(Ana, Now.AddDays(-1), Pub),
            Fact(Ana, Now.AddDays(-2), party: Id(9), drink: "Vino", category: DrinkCategory.Wine, quantity: 5),
            Fact(Luis, venue: Bar),
            Fact(Luis, Now.AddDays(-1), Bar),
            Fact(Luis, Now.AddDays(-2), party: Id(9)),
        ];
        RoundFact[] rounds = [new(Id(1), Ana, Now, [Luis]), new(Id(2), Ana, Now, [Luis, Eva]), new(Id(3), Luis, Now, [Ana])];
        var h = HeadToHeadComparisonService.Compare(Ana, Luis, facts, rounds, new Dictionary<Guid, int> { [Luis] = 2 });
        Assert.Equal((2, 1), (h.One.RoundsPaidToOther, h.Other.RoundsPaidToOther));
        Assert.Equal((0, 2), (h.One.EventsWon, h.Other.EventsWon));
        Assert.Equal(2, h.SharedNights); // La de ayer, cada uno en un bar.
        Assert.Equal([Bar], h.SharedVenues);
        Assert.Equal(("Vino", DrinkCategory.Wine, 11), (h.One.FavoriteDrink, h.One.TopCategory, h.One.Points));
        Assert.Null(HeadToHeadComparisonService.Compare(Ana, Eva, facts, [], new Dictionary<Guid, int>()).Other.TopCategory);
        Assert.Throws<DomainException>(() => HeadToHeadComparisonService.Compare(Ana, Ana, facts, [], new Dictionary<Guid, int>()));
    }

    [Fact]
    public void Wrapped()
    {
        Assert.Equal(
            (new DateOnly(2028, 2, 1), new DateOnly(2028, 2, 29)),
            (WrappedSummaryService.RangeOf(2028, 2).From!.Value, WrappedSummaryService.RangeOf(2028, 2).To)
        );
        Assert.Equal(new DateOnly(2026, 12, 31), WrappedSummaryService.RangeOf(2026, null).To);
        Assert.Throws<DomainException>(() => WrappedSummaryService.RangeOf(2026, 13));
        var s = WrappedSummaryService.Of(
            [
                Fact(venue: Bar, spent: 2.5m),
                Fact(at: Now.AddDays(-1), venue: Pub, quantity: 2),
                Fact(at: Now.AddDays(-1), venue: Pub, drink: "Vino"),
            ],
            [Fact(Luis, venue: Bar), Fact(Luis, Now.AddDays(-1), Pub), Fact(Eva, venue: Bar), Fact(Id(8), venue: Pena)],
            10
        );
        Assert.Equal((9, 4, 2, 12.5m, "Cerveza", 3), (s.Points, s.Drinks, s.Nights, s.Spent, s.TopDrink, s.TopDrinkCount));
        Assert.Equal((Pub, new Companion(Luis, 2), 4), (s.TopVenueId, s.BestCompanion, s.DrinksByMonth[11]));
        var empty = WrappedSummaryService.Of([], [], 0);
        Assert.Equal((0, null, null, null), (empty.Points, empty.TopDrink, empty.TopVenueId, empty.BestCompanion));
    }
}
