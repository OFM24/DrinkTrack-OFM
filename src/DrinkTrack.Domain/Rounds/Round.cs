using DrinkTrack.Domain.Common;
using DrinkTrack.Domain.Consumptions;
using DrinkTrack.Domain.Drinks;

namespace DrinkTrack.Domain.Rounds;

public sealed record RoundRecorded(Guid RoundId, Guid InvitedBy) : IDomainEvent;
public sealed record RoundCancelled(Guid RoundId, Guid InvitedBy) : IDomainEvent;

public class RoundRecipient
{
    private RoundRecipient() { }

    internal RoundRecipient(Guid participantId, Guid consumptionId) => (ParticipantId, ConsumptionId) = (participantId, consumptionId);

    public Guid Id { get; private set; } = Guid.CreateVersion7();
    public Guid ParticipantId { get; private set; }
    public Guid ConsumptionId { get; private set; }
}

/// <summary>Una ronda que paga alguien. Crea una consumición por persona, y anularla las borra todas.</summary>
public class Round : AggregateRoot
{
    public const int MaxRecipients = 30;
    public static readonly TimeSpan CancelWindow = TimeSpan.FromHours(12);
    private readonly List<RoundRecipient> _recipients = [];

    private Round() { }

    private Round(Guid invitedBy, Guid formatId, Guid? groupId, Occasion occasion, Money? totalCost, DateTime nowUtc) =>
        (InvitedBy, FormatId, GroupId, VenueId, EventId, TotalCost, RecordedAt) = (invitedBy, formatId, groupId, occasion.VenueId, occasion.EventId, totalCost, nowUtc.ToSecond());

    public Guid InvitedBy { get; private set; }
    public Guid FormatId { get; private set; }
    public Guid? GroupId { get; private set; }
    public Guid? VenueId { get; private set; }
    public Guid? EventId { get; private set; }
    public Money? TotalCost { get; private set; }
    public LogicalNightDate Night { get; private set; }
    public DateTime RecordedAt { get; private set; }
    public IReadOnlyList<RoundRecipient> Recipients => _recipients;

    /// <param name="allowed">Quienes pueden recibirla: los del grupo, los del evento o quienes comparten algún grupo con quien invita.</param>
    /// <param name="inEvent">Para quiénes cuenta también en el evento.</param>
    public static (Round Round, IReadOnlyList<Consumption> Consumptions) Invite(Guid invitedBy, IReadOnlyCollection<Guid> recipients, IReadOnlySet<Guid> allowed, Drink drink, Guid formatId, Guid? groupId,
        Occasion occasion, IReadOnlySet<Guid> inEvent, Money? totalCost, NightCalendar calendar, DateTime nowUtc)
    {
        var people = recipients.Distinct().ToList();
        if (people.All(p => p == invitedBy)) throw new DomainException("Una ronda necesita al menos a otra persona.");
        if (people.Count > MaxRecipients) throw new DomainException($"Una ronda es para {MaxRecipients} personas como mucho.");
        if (people.Any(p => p != invitedBy && !allowed.Contains(p))) throw new ForbiddenException("Solo puedes invitar a gente de tu grupo o del evento.");
        var round = new Round(invitedBy, formatId, groupId, occasion, totalCost, nowUtc);
        var consumptions = people.Select(p => new Consumption(p, drink, formatId, 1, null, occasion with { RoundId = round.Id, EventId = inEvent.Contains(p) ? occasion.EventId : null }, calendar, nowUtc)).ToList();
        round.Night = consumptions[0].Night;
        round._recipients.AddRange(consumptions.Select(c => new RoundRecipient(c.ParticipantId, c.Id)));
        round.Raise(new RoundRecorded(round.Id, invitedBy));
        return (round, consumptions);
    }

    public void Cancel(Guid by, IReadOnlyCollection<Consumption> consumptions, DateTime nowUtc)
    {
        if (by != InvitedBy) throw new ForbiddenException("Solo puede anularla quien invitó.");
        if (nowUtc - RecordedAt > CancelWindow) throw new DomainException($"Una ronda se puede anular durante {CancelWindow.TotalHours:0} horas.");
        if (consumptions.Any(c => c.RoundId != Id)) throw new DomainException("Esa consumición no es de esta ronda.");
        foreach (var consumption in consumptions) consumption.Discard();
        Raise(new RoundCancelled(Id, InvitedBy));
    }

    /// <summary>Alguien ha borrado la suya: no se la tomó.</summary>
    /// <returns>True si ya no queda nadie más que quien invitó, y la ronda sobra.</returns>
    public bool Drop(Guid consumptionId)
    {
        _recipients.RemoveAll(r => r.ConsumptionId == consumptionId);
        return _recipients.All(r => r.ParticipantId == InvitedBy);
    }
}
