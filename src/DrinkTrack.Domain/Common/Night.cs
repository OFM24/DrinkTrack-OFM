namespace DrinkTrack.Domain.Common;

/// <summary>La jornada a la que pertenece un momento: las 02:30 del domingo son todavía la noche del sábado.</summary>
public readonly record struct LogicalNightDate(DateOnly Value)
{
    /// <summary>El viernes de su fin de semana, si es noche de viernes, sábado o domingo.</summary>
    public DateOnly? Weekend =>
        Value.DayOfWeek switch
        {
            DayOfWeek.Friday => Value,
            DayOfWeek.Saturday => Value.AddDays(-1),
            DayOfWeek.Sunday => Value.AddDays(-2),
            _ => null,
        };

    public override string ToString() => Value.ToString("yyyy-MM-dd");
}

public enum TimePeriod
{
    Tonight,
    Week,
    Month,
    Year,
    AllTime,
}

/// <summary>Jornadas entre dos fechas, ambas incluidas. Sin inicio: desde siempre.</summary>
public sealed record NightRange
{
    public NightRange(DateOnly? from, DateOnly to)
    {
        if (from > to)
            throw new DomainException("La fecha de fin no puede ser anterior a la de inicio.");
        (From, To) = (from, to);
    }

    public DateOnly? From { get; }
    public DateOnly To { get; }

    public bool Contains(LogicalNightDate night) => (From is null || night.Value >= From) && night.Value <= To;
}

/// <summary>Traduce instantes UTC a jornadas, con la hora local y el corte de madrugada.</summary>
public sealed class NightCalendar
{
    public const string DefaultZone = "Europe/Madrid";
    private readonly TimeZoneInfo _zone;

    public NightCalendar(int cutoffHour = 6, string zone = DefaultZone)
    {
        if (cutoffHour is < 0 or > 12)
            throw new DomainException("La jornada debe cortar entre las 0 y las 12.");
        (CutoffHour, _zone) = (cutoffHour, TimeZoneInfo.FindSystemTimeZoneById(zone));
    }

    public int CutoffHour { get; }

    public DateTime Local(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), _zone);

    // Por la hora del reloj y no restando horas: así el cambio de hora no mueve el corte.
    public LogicalNightDate NightOf(DateTime utc)
    {
        var local = Local(utc);
        return new(DateOnly.FromDateTime(local).AddDays(local.Hour < CutoffHour ? -1 : 0));
    }

    public NightRange RangeOf(TimePeriod period, DateTime nowUtc)
    {
        var tonight = NightOf(nowUtc).Value;
        return new(
            period switch
            {
                TimePeriod.Tonight => tonight,
                TimePeriod.Week => tonight.AddDays(-(((int)tonight.DayOfWeek + 6) % 7)), // Desde el lunes.
                TimePeriod.Month => new DateOnly(tonight.Year, tonight.Month, 1),
                TimePeriod.Year => new DateOnly(tonight.Year, 1, 1),
                TimePeriod.AllTime => null,
                _ => throw new DomainException("El periodo no es válido."),
            },
            tonight
        );
    }
}
