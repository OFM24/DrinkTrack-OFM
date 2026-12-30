using DrinkTrack.Domain.Common;
using DrinkTrack.Domain.Drinks;

namespace DrinkTrack.Domain.Consumptions;

public sealed record ConsumptionRecorded(Guid ConsumptionId, Guid ParticipantId, Guid? VenueId, LogicalNightDate Night) : IDomainEvent;
/// <summary>Cambió dónde, cuándo o cuánto. Hay que rehacer también las cuentas de como estaba antes.</summary>
public sealed record ConsumptionCorrected(Guid ConsumptionId, Guid ParticipantId, Guid? OldVenueId, Guid? VenueId, LogicalNightDate OldNight, LogicalNightDate Night) : IDomainEvent;
public sealed record ConsumptionDeleted(Guid ConsumptionId, Guid ParticipantId, Guid? VenueId, LogicalNightDate Night) : IDomainEvent;

/// <summary>Parece un doble toque. Se puede repetir confirmándolo.</summary>
public class DoubleTapException() : ConflictException("Acabas de apuntar lo mismo hace unos segundos. ¿Apuntar otra?");

public static class DoubleTapGuard
{
    public static readonly TimeSpan Window = TimeSpan.FromSeconds(15);

    /// <param name="lastSame">Cuándo se apuntó por última vez lo mismo, no cuándo se tomó.</param>
    public static void Check(DateTime? lastSame, DateTime nowUtc, bool confirmed)
    {
        if (!confirmed && lastSame is { } last && nowUtc - last < Window) throw new DoubleTapException();
    }
}

public enum ReactionType { Cheers, Fire, Skull, Clap }

public class Reaction
{
    private Reaction() { }

    internal Reaction(Guid participantId, ReactionType type) => (ParticipantId, Type) = (participantId, type);

    public Guid Id { get; private set; } = Guid.CreateVersion7();
    public Guid ParticipantId { get; private set; }
    public ReactionType Type { get; private set; }

    internal void Change(ReactionType type) => Type = type;
}

/// <summary>Dónde y en qué contexto se toma.</summary>
public sealed record Occasion(DateTime At, Guid? VenueId = null, Guid? EventId = null, Guid? RoundId = null);

/// <summary>Algo que se ha tomado alguien. Guarda una copia de cómo era la bebida: cambiar el catálogo no toca el pasado.</summary>
public class Consumption : AggregateRoot
{
    public const int MaxQuantity = 10, MaxAgeDays = 365;
    private static readonly TimeSpan ClockSkew = TimeSpan.FromMinutes(2);
    private readonly List<Reaction> _reactions = [];

    private Consumption() { }

    public Consumption(Guid participantId, Drink drink, Guid formatId, int quantity, Money? unitPrice, Occasion occasion, NightCalendar calendar, DateTime nowUtc)
    {
        var format = drink.Available(formatId);
        (ParticipantId, FormatId, DrinkId, DrinkName, FormatName, Category) = (participantId, format.Id, drink.Id, drink.Name, format.Name, drink.Category);
        (UnitPoints, Volume, Alcohol, UnitPrice) = (format.Points, format.Volume, format.Alcohol, unitPrice);
        (VenueId, EventId, RoundId, RecordedAt) = (occasion.VenueId, occasion.EventId, occasion.RoundId, nowUtc.ToSecond());
        Count(quantity);
        Place(occasion.At, calendar, nowUtc);
        Raise(new ConsumptionRecorded(Id, participantId, VenueId, Night));
    }

    public Guid ParticipantId { get; private set; }
    public Guid DrinkId { get; private set; }
    public Guid FormatId { get; private set; }
    public string DrinkName { get; private set; } = "";
    public string FormatName { get; private set; } = "";
    public DrinkCategory Category { get; private set; }
    public Points UnitPoints { get; private set; } = null!;
    public VolumeMl Volume { get; private set; } = null!;
    public AlcoholPercentage Alcohol { get; private set; } = null!;
    public int Quantity { get; private set; }
    /// <summary>Totales, con la cantidad incluida.</summary>
    public int PointsAwarded { get; private set; }
    public decimal AlcoholGrams { get; private set; }
    public decimal StandardUnits { get; private set; }
    public Money? UnitPrice { get; private set; }
    public DateTime ConsumedAt { get; private set; }
    public DateTime RecordedAt { get; private set; }
    public LogicalNightDate Night { get; private set; }
    public Guid? VenueId { get; private set; }
    public Guid? EventId { get; private set; }
    public Guid? RoundId { get; private set; }
    public IReadOnlyList<Reaction> Reactions => _reactions;

    public void Correct(Guid by, int quantity, Money? unitPrice, DateTime at, Guid? venueId, Guid? eventId, NightCalendar calendar, DateTime nowUtc)
    {
        DemandAuthor(by);
        if (RoundId is not null && quantity != Quantity) throw new DomainException("Es de una ronda: la cantidad la puso quien invitó.");
        var (oldVenue, oldNight) = (VenueId, Night);
        Count(quantity);
        Place(at, calendar, nowUtc);
        (UnitPrice, VenueId, EventId) = (unitPrice, venueId, eventId);
        Raise(new ConsumptionCorrected(Id, ParticipantId, oldVenue, VenueId, oldNight, Night));
    }

    public void Delete(Guid by) { DemandAuthor(by); Discard(); }

    /// <summary>La borra su ronda al anularse.</summary>
    internal void Discard() => Raise(new ConsumptionDeleted(Id, ParticipantId, VenueId, Night));

    /// <summary>Una por persona: otra la sustituye y null la quita.</summary>
    public void React(Guid participant, ReactionType? type)
    {
        if (type is { } t && !Enum.IsDefined(t)) throw new DomainException("La reacción no es válida.");
        var mine = _reactions.SingleOrDefault(r => r.ParticipantId == participant);
        if (type is null) { if (mine is not null) _reactions.Remove(mine); }
        else if (mine is null) _reactions.Add(new(participant, type.Value));
        else mine.Change(type.Value);
    }

    private void Count(int quantity)
    {
        Quantity = quantity is >= 1 and <= MaxQuantity ? quantity : throw new DomainException($"La cantidad va de 1 a {MaxQuantity}.");
        var metrics = AlcoholMetricsService.Of(Volume, Alcohol, quantity);
        (PointsAwarded, AlcoholGrams, StandardUnits) = (UnitPoints.Value * quantity, metrics.Grams, metrics.StandardUnits);
    }

    private void Place(DateTime at, NightCalendar calendar, DateTime nowUtc)
    {
        if (at > nowUtc + ClockSkew) throw new DomainException("No se puede apuntar algo que aún no ha pasado.");
        if (at < nowUtc.AddDays(-MaxAgeDays)) throw new DomainException("Solo se puede apuntar lo del último año.");
        ConsumedAt = (at > nowUtc ? nowUtc : at).ToSecond(); // El reloj del móvil puede ir algo adelantado.
        Night = calendar.NightOf(ConsumedAt);
    }

    private void DemandAuthor(Guid by) { if (by != ParticipantId) throw new ForbiddenException("Solo puede cambiarla quien la tomó."); }
}
