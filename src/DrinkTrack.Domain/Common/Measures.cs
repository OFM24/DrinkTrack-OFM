namespace DrinkTrack.Domain.Common;

public sealed record Points
{
    public const int Max = 100;

    public Points(int value) => Value = value is > 0 and <= Max ? value : throw new DomainException($"Los puntos van de 1 a {Max}.");

    public int Value { get; }

    /// <summary>Lo que vale una bebida si nadie dice otra cosa: dos puntos por UBE, entre 1 y 10. Así nadie sube en el ranking inventándose un formato.</summary>
    public static Points Suggested(AlcoholMetrics metrics) =>
        new((int)Math.Clamp(decimal.Round(metrics.StandardUnits * 2, MidpointRounding.AwayFromZero), 1, 10));
}

public sealed record VolumeMl
{
    public const int Max = 5000;

    public VolumeMl(int value) =>
        Value = value is > 0 and <= Max ? value : throw new DomainException($"La cantidad debe estar entre 1 y {Max} ml.");

    public int Value { get; }
}

public sealed record AlcoholPercentage
{
    public AlcoholPercentage(decimal value)
    {
        value = decimal.Round(value, 1, MidpointRounding.AwayFromZero);
        Value = value is >= 0 and <= 100 ? value : throw new DomainException("La graduación va de 0 a 100.");
    }

    public decimal Value { get; }
}

/// <summary>Euros.</summary>
public sealed record Money
{
    public const decimal Max = 5000m;

    public Money(decimal amount)
    {
        if (amount is < 0 or > Max)
            throw new DomainException($"El precio debe estar entre 0 y {Max:0} €.");
        Amount = decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
    }

    public decimal Amount { get; }

    public static Money? Of(decimal? amount) => amount is { } a ? new(a) : null;
}

public sealed record GeoCoordinates
{
    public GeoCoordinates(decimal latitude, decimal longitude)
    {
        if (latitude is < -90 or > 90 || longitude is < -180 or > 180)
            throw new DomainException("Las coordenadas no son válidas.");
        (Latitude, Longitude) = (decimal.Round(latitude, 5), decimal.Round(longitude, 5));
    }

    public decimal Latitude { get; }
    public decimal Longitude { get; }
}

/// <summary>Alcohol puro de una bebida. En España, una UBE son 10 gramos.</summary>
public sealed record AlcoholMetrics
{
    public const decimal EthanolDensity = 0.789m,
        GramsPerUnit = 10m;

    internal AlcoholMetrics(decimal grams) =>
        (Grams, StandardUnits) = (
            decimal.Round(grams, 2, MidpointRounding.AwayFromZero),
            decimal.Round(grams / GramsPerUnit, 2, MidpointRounding.AwayFromZero)
        );

    public decimal Grams { get; }
    public decimal StandardUnits { get; }
}

public static class AlcoholMetricsService
{
    public static AlcoholMetrics Of(VolumeMl volume, AlcoholPercentage alcohol, int quantity = 1) =>
        new(quantity * volume.Value * alcohol.Value / 100m * AlcoholMetrics.EthanolDensity);
}
