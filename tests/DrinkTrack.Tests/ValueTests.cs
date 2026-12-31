using DrinkTrack.Domain.Common;
using DrinkTrack.Domain.Participants;
using static DrinkTrack.Tests.Make;

namespace DrinkTrack.Tests;

public class ValueTests
{
    [Theory]
    [InlineData(250, 5, 1, 9.86, 0.99)] // La caña de las tablas del ministerio: una UBE.
    [InlineData(300, 8, 1, 18.94, 1.89)] // Un combinado: dos.
    [InlineData(330, 5, 3, 39.06, 3.91)]
    [InlineData(330, 0, 1, 0, 0)]
    public void Gramos_y_UBE(int ml, double percentage, int quantity, double grams, double units)
    {
        var m = AlcoholMetricsService.Of(new(ml), new((decimal)percentage), quantity);
        Assert.Equal(((decimal)grams, (decimal)units), (m.Grams, m.StandardUnits));
    }

    [Theory]
    [InlineData(330, 0, 1)] // Sin alcohol también suma algo.
    [InlineData(200, 5, 2)]
    [InlineData(330, 5, 3)]
    [InlineData(5000, 40, 10)] // Nadie sube en el ranking inventándose un barril.
    public void Los_puntos_salen_del_alcohol(int ml, double percentage, int points) =>
        Assert.Equal(points, Points.Suggested(AlcoholMetricsService.Of(new(ml), new((decimal)percentage))).Value);

    [Fact]
    public void Ningun_valor_puede_existir_mal()
    {
        Assert.Throws<DomainException>(() => new Points(0));
        Assert.Throws<DomainException>(() => new Points(101));
        Assert.Throws<DomainException>(() => new VolumeMl(0));
        Assert.Throws<DomainException>(() => new AlcoholPercentage(-1));
        Assert.Throws<DomainException>(() => new AlcoholPercentage(101));
        Assert.Throws<DomainException>(() => new Money(-.01m));
        Assert.Throws<DomainException>(() => new GeoCoordinates(91, 0));
        Assert.Throws<DomainException>(() => new CoreUserId(Guid.Empty));
        Assert.Throws<DomainException>(() => new PersonalLimits(0, null, LimitPeriod.Night));
        Assert.Throws<DomainException>(() => new NightRange(new(2026, 1, 2), new(2026, 1, 1)));
        Assert.Throws<DomainException>(() => new NightCalendar(13));
    }

    [Fact]
    public void La_madrugada_es_de_la_noche_anterior()
    {
        Assert.Equal(Night(2026, 12, 12), Calendar.NightOf(Utc(2026, 12, 13, 1, 30))); // 02:30 del domingo en Madrid.
        Assert.Equal(Night(2026, 12, 12), Calendar.NightOf(Utc(2026, 12, 13, 4, 59))); // 05:59
        Assert.Equal(Night(2026, 12, 13), Calendar.NightOf(Utc(2026, 12, 13, 5, 0))); // 06:00
        Assert.Equal(Night(2026, 12, 13), new NightCalendar(4).NightOf(Utc(2026, 12, 13, 3, 0)));
    }

    [Fact]
    public void El_cambio_de_hora_no_mueve_el_corte()
    {
        // Verano: UTC+2. La noche del cambio (25 de octubre de 2026) a las 3 vuelven a ser las 2.
        Assert.Equal(Night(2026, 7, 10), Calendar.NightOf(Utc(2026, 7, 11, 3, 59)));
        Assert.Equal(Night(2026, 7, 11), Calendar.NightOf(Utc(2026, 7, 11, 4, 0)));
        Assert.Equal(Night(2026, 10, 24), Calendar.NightOf(Utc(2026, 10, 25, 4, 59)));
        Assert.Equal(Night(2026, 10, 25), Calendar.NightOf(Utc(2026, 10, 25, 5, 0)));
        Assert.Equal(Night(2026, 3, 28), Calendar.NightOf(Utc(2026, 3, 29, 3, 59)));
        Assert.Equal(Night(2026, 3, 29), Calendar.NightOf(Utc(2026, 3, 29, 4, 0)));
    }

    [Fact]
    public void Los_periodos_van_por_jornadas()
    {
        var early = Utc(2027, 1, 1, 2, 0); // Nochevieja, a las 03:00: aún es 2026.
        Assert.Equal((new DateOnly(2026, 12, 31), new DateOnly(2026, 12, 31)), Range(TimePeriod.Tonight));
        Assert.Equal((new DateOnly(2026, 12, 28), new DateOnly(2026, 12, 31)), Range(TimePeriod.Week));
        Assert.Equal((new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31)), Range(TimePeriod.Month));
        Assert.Equal((new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31)), Range(TimePeriod.Year));
        Assert.Equal(((DateOnly?)null, new DateOnly(2026, 12, 31)), Range(TimePeriod.AllTime));
        Assert.Equal(new DateOnly(2026, 12, 7), Calendar.RangeOf(TimePeriod.Week, Utc(2026, 12, 13, 12)).From); // El domingo cierra la semana.

        (DateOnly?, DateOnly) Range(TimePeriod p) => (Calendar.RangeOf(p, early).From, Calendar.RangeOf(p, early).To);
    }

    [Theory]
    [InlineData("Bar Pepe", "  bar   PEPÉ ")]
    [InlineData("O'Hara", "ohara")]
    [InlineData("Café-Bar La Peña", "cafe bar la pena")]
    public void Los_nombres_se_comparan_sin_adornos(string one, string other) => Assert.Equal(Text.Normalize(one), Text.Normalize(other));
}
