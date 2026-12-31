using DrinkTrack.Domain.Common;

namespace DrinkTrack.Domain.Rankings;

/// <summary>Lo que suma una persona en un ámbito y un periodo. LastAt es cuando alcanzó sus puntos.</summary>
public sealed record Tally(Guid ParticipantId, int Points, int Drinks, int Nights, DateTime LastAt);

/// <param name="Gap">Puntos que le faltan para igualar al de arriba.</param>
public sealed record Standing(int Position, Tally Tally, int Gap);

public static class RankingDomainService
{
    public static IReadOnlyList<Standing> Rank(IEnumerable<Tally> tallies)
    {
        var ordered = Order(tallies).ToList();
        return [.. ordered.Select((t, i) => new Standing(i + 1, t, i == 0 ? 0 : ordered[i - 1].Points - t.Points))];
    }

    /// <summary>Más puntos; con menos consumiciones; en más jornadas; quien llegó antes. El identificador, solo para que el orden sea siempre el mismo.</summary>
    public static IOrderedEnumerable<Tally> Order(IEnumerable<Tally> tallies) =>
        tallies
            .OrderByDescending(t => t.Points)
            .ThenBy(t => t.Drinks)
            .ThenByDescending(t => t.Nights)
            .ThenBy(t => t.LastAt)
            .ThenBy(t => t.ParticipantId);
}

public sealed record RankingLeaderChanged(Guid? GroupId, Guid LeaderId, Guid PreviousId) : IDomainEvent;

/// <summary>Quién va primero este mes, en un grupo o entre todos. Se guarda para saber cuándo cambia.</summary>
public class RankingLeadership : AggregateRoot
{
    private RankingLeadership() { }

    public RankingLeadership(Guid? groupId, DateOnly month, Guid leaderId) => (GroupId, Month, LeaderId) = (groupId, month, leaderId);

    public Guid? GroupId { get; private set; }
    public DateOnly Month { get; private set; }
    public Guid LeaderId { get; private set; }

    public void Update(Guid leaderId)
    {
        if (leaderId == LeaderId)
            return;
        Raise(new RankingLeaderChanged(GroupId, leaderId, LeaderId));
        LeaderId = leaderId;
    }
}
