using DrinkTrack.Domain.Common;
using DrinkTrack.Domain.Participants;
using static DrinkTrack.Tests.Make;

namespace DrinkTrack.Tests;

public class StreakTests
{
    private static readonly LogicalNightDate Saturday = Night(2026, 12, 12);

    private static LogicalNightDate Back(int days) => new(Saturday.Value.AddDays(-days));

    [Fact]
    public void Dias_seguidos()
    {
        Assert.Equal(StreakInfo.None, StreakCalculatorService.Daily([], Saturday));
        Assert.Equal(new(3, 3), StreakCalculatorService.Daily([Back(0), Back(1), Back(2), Back(2)], Saturday));
        Assert.Equal(new(2, 2), StreakCalculatorService.Daily([Back(1), Back(2)], Saturday)); // Hoy aún no ha acabado.
        Assert.Equal(new(0, 2), StreakCalculatorService.Daily([Back(2), Back(3)], Saturday));
        Assert.Equal(new(1, 3), StreakCalculatorService.Daily([Back(0), Back(5), Back(6), Back(7)], Saturday));
    }

    [Fact]
    public void Fines_de_semana_seguidos()
    {
        // Viernes, sábado y domingo son el mismo; entre semana no cuenta.
        Assert.Equal(new(1, 1), StreakCalculatorService.Weekends([Night(2026, 12, 11), Night(2026, 12, 12), Night(2026, 12, 9)], Saturday));
        Assert.Equal(new(3, 3), StreakCalculatorService.Weekends([Night(2026, 12, 11), Night(2026, 12, 6), Night(2026, 11, 28)], Saturday));
        Assert.Equal(new(2, 2), StreakCalculatorService.Weekends([Night(2026, 12, 6), Night(2026, 11, 28)], Saturday)); // Este aún está a tiempo.
        Assert.Equal(new(0, 1), StreakCalculatorService.Weekends([Night(2026, 11, 28)], Saturday));
        // El miércoles, el último fin de semana es el pasado: sigue viva aunque en ese no saliera.
        Assert.Equal(new(1, 1), StreakCalculatorService.Weekends([Night(2026, 12, 5)], Night(2026, 12, 16)));
        Assert.Equal(new(0, 1), StreakCalculatorService.Weekends([Night(2026, 12, 5)], Night(2026, 12, 23)));
    }

    [Fact]
    public void Un_hito_se_anuncia_una_vez()
    {
        var p = new Participant(new(Ana), "Ana", Now);
        p.UpdateStreaks(new(1, 1), new(3, 3));
        Assert.Empty(p.PullEvents());
        p.UpdateStreaks(new(1, 1), new(4, 4));
        Assert.Equal([new StreakMilestoneReached(p.Id, 4)], p.PullEvents());
        p.UpdateStreaks(new(1, 1), new(4, 4));
        Assert.Empty(p.PullEvents());
        p.UpdateStreaks(new(9, 9), new(1, 4)); // Días seguidos no se celebran, ni rehacer una racha ya hecha.
        p.UpdateStreaks(new(9, 9), new(4, 4));
        Assert.Empty(p.PullEvents());
    }

    [Fact]
    public void El_aviso_personal_es_suave()
    {
        Assert.Null(PersonalLimitsService.Check(new(null, null, LimitPeriod.Night), 50, 50));
        Assert.Equal(LimitLevel.Ok, PersonalLimitsService.Check(new(5, null, LimitPeriod.Night), 3.9m, 999));
        Assert.Equal(LimitLevel.Near, PersonalLimitsService.Check(new(5, null, LimitPeriod.Night), 4, 0));
        Assert.Equal(LimitLevel.Over, PersonalLimitsService.Check(new(5, 20, LimitPeriod.Week), 1, 20)); // Manda el que esté más cerca.
    }
}
