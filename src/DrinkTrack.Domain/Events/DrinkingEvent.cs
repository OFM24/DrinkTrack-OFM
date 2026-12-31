using DrinkTrack.Domain.Common;
using DrinkTrack.Domain.Consumptions;
using DrinkTrack.Domain.Rankings;

namespace DrinkTrack.Domain.Events;

public enum EventStatus
{
    Scheduled,
    Active,
    Closed,
}

/// <summary>Cómo quedó al cerrarse. No cambia aunque después se corrija algo.</summary>
/// <param name="PeakHour">Hora local, de 0 a 23, en la que más se apuntó.</param>
public sealed record EventSummary(
    Guid? MvpId,
    int MvpPoints,
    int Participants,
    int Drinks,
    decimal Liters,
    decimal StandardUnits,
    string? StarDrink,
    int? PeakHour,
    Guid? TopVenueId
)
{
    public static EventSummary Of(IReadOnlyCollection<ConsumptionFact> facts, NightCalendar calendar)
    {
        var mvp = RankingDomainService.Order(facts.Tally()).FirstOrDefault();
        var people = facts.Select(f => f.ParticipantId).Distinct().Count();
        return new(
            mvp?.ParticipantId,
            mvp?.Points ?? 0,
            people,
            facts.Sum(f => f.Quantity),
            facts.Liters(),
            facts.Sum(f => f.StandardUnits),
            facts.Favorite(f => f.DrinkName),
            PeakHourOf(facts, calendar),
            facts.FavoriteVenue()
        );
    }

    private static int? PeakHourOf(IReadOnlyCollection<ConsumptionFact> facts, NightCalendar calendar) =>
        facts
            .GroupBy(f => calendar.Local(f.ConsumedAt).Hour)
            .OrderByDescending(g => g.Sum(f => f.Quantity))
            .ThenBy(g => g.Min(f => f.ConsumedAt))
            .FirstOrDefault()
            ?.Key;
}

public sealed record DrinkingEventClosed(Guid EventId, Guid? GroupId, Guid? MvpId) : IDomainEvent;

public class EventParticipant
{
    private EventParticipant() { }

    internal EventParticipant(Guid participantId, DateTime joinedAt) => (ParticipantId, JoinedAt) = (participantId, joinedAt);

    public Guid Id { get; private set; } = Guid.CreateVersion7();
    public Guid ParticipantId { get; private set; }
    public DateTime JoinedAt { get; private set; }
}

/// <summary>Una salida o unas fiestas. Mientras está activa, lo que apuntan los inscritos cuenta para ella.</summary>
public class DrinkingEvent : AggregateRoot
{
    public const int MaxDays = 31;
    private readonly List<EventParticipant> _participants = [];

    private DrinkingEvent() { }

    public DrinkingEvent(Guid createdBy, Guid? groupId, string name, DateTime startsAt, DateTime endsAt, DateTime nowUtc)
    {
        (CreatedBy, GroupId) = (createdBy, groupId);
        Set(name, startsAt, endsAt, nowUtc);
        _participants.Add(new(createdBy, nowUtc));
    }

    public string Name { get; private set; } = "";
    public Guid? GroupId { get; private set; }
    public Guid CreatedBy { get; private set; }
    public DateTime StartsAt { get; private set; }
    public DateTime EndsAt { get; private set; }
    public DateTime? ClosedAt { get; private set; }
    public EventSummary? Summary { get; private set; }
    public IReadOnlyList<EventParticipant> Participants => _participants;

    public EventStatus StatusAt(DateTime now)
    {
        if (ClosedAt is not null)
            return EventStatus.Closed;
        return now < StartsAt ? EventStatus.Scheduled : EventStatus.Active;
    }

    public bool Has(Guid participant) => _participants.Any(p => p.ParticipantId == participant);

    /// <summary>Si lo que alguien toma en ese momento cuenta para este evento.</summary>
    public bool Covers(Guid participant, DateTime at) => ClosedAt is null && at >= StartsAt && at < EndsAt && Has(participant);

    public void DemandCovers(Guid participant, DateTime at)
    {
        if (!Covers(participant, at))
            throw new DomainException($"«{Name}» no está en marcha a esa hora, o no estás apuntado.");
    }

    /// <summary>Si lo que ya contaba sigue contando al corregir la hora. Uno cerrado no cambia: su resumen ya está hecho.</summary>
    public bool Keeps(Guid participant, DateTime at) => ClosedAt is not null || Covers(participant, at);

    /// <summary>Para cuál cuenta lo que alguien toma sin elegir evento: si hay varios en marcha, el último en empezar.</summary>
    public static DrinkingEvent? CountingFor(Guid participant, DateTime at, IEnumerable<DrinkingEvent> open) =>
        open.Where(e => e.Covers(participant, at)).MaxBy(e => (e.StartsAt, e.Id));

    public void Edit(Guid by, bool groupAdmin, string name, DateTime startsAt, DateTime endsAt, DateTime nowUtc)
    {
        DemandOwner(by, groupAdmin);
        DemandOpen();
        Set(name, startsAt, endsAt, nowUtc);
    }

    public void Join(Guid participant, DateTime nowUtc)
    {
        DemandOpen();
        if (!Has(participant))
            _participants.Add(new(participant, nowUtc));
    }

    public void Leave(Guid participant)
    {
        DemandOpen();
        _participants.RemoveAll(p => p.ParticipantId == participant);
    }

    public void Close(Guid by, bool groupAdmin, IReadOnlyCollection<ConsumptionFact> facts, NightCalendar calendar, DateTime nowUtc)
    {
        DemandOwner(by, groupAdmin);
        if (StatusAt(nowUtc) == EventStatus.Scheduled)
            throw new DomainException("El evento aún no ha empezado.");
        Close(facts, calendar, nowUtc);
    }

    /// <summary>Al pasar su fecha de fin se cierra solo.</summary>
    public void Expire(IReadOnlyCollection<ConsumptionFact> facts, NightCalendar calendar, DateTime nowUtc)
    {
        if (nowUtc < EndsAt)
            throw new DomainException("El evento aún no ha terminado.");
        Close(facts, calendar, nowUtc);
    }

    private void Close(IReadOnlyCollection<ConsumptionFact> facts, NightCalendar calendar, DateTime nowUtc)
    {
        DemandOpen();
        (ClosedAt, Summary) = (nowUtc.ToSecond(), EventSummary.Of([.. facts.Where(f => f.EventId == Id)], calendar));
        Raise(new DrinkingEventClosed(Id, GroupId, Summary.MvpId));
    }

    private void Set(string name, DateTime startsAt, DateTime endsAt, DateTime nowUtc)
    {
        if (endsAt <= startsAt)
            throw new DomainException("El evento debe terminar después de empezar.");
        if (endsAt - startsAt > TimeSpan.FromDays(MaxDays))
            throw new DomainException($"Un evento dura {MaxDays} días como mucho.");
        if (endsAt <= nowUtc)
            throw new DomainException("El evento debe terminar en el futuro.");
        (Name, StartsAt, EndsAt) = (Text.Required(name, 80, "El nombre"), startsAt.ToSecond(), endsAt.ToSecond());
    }

    private void DemandOpen()
    {
        if (ClosedAt is not null)
            throw new DomainException("El evento ya está cerrado.");
    }

    private void DemandOwner(Guid by, bool groupAdmin)
    {
        if (by != CreatedBy && !groupAdmin)
            throw new ForbiddenException("Solo puede hacerlo quien creó el evento o un administrador del grupo.");
    }
}
