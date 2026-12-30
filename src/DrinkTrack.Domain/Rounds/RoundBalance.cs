namespace DrinkTrack.Domain.Rounds;

public sealed record RoundFact(Guid RoundId, Guid InvitedBy, DateTime At, IReadOnlyCollection<Guid> Recipients);

/// <param name="Given">Bebidas que ha pagado a otros.</param>
/// <param name="Received">Bebidas que le han pagado.</param>
public sealed record RoundBalance(Guid ParticipantId, int Rounds, int Given, int Received, DateTime? LastInvitedAt)
{
    public int Net => Given - Received;
}

public static class RoundBalanceService
{
    /// <summary>Entre todos suman cero: lo que uno invita, otro lo recibe. Lo que se paga uno mismo no cuenta.</summary>
    public static IReadOnlyList<RoundBalance> Balance(IReadOnlyCollection<RoundFact> rounds, IEnumerable<Guid> people)
    {
        var everyone = people.ToHashSet();
        return [.. everyone.Select(p =>
        {
            var mine = rounds.Where(r => r.InvitedBy == p).ToList();
            return new RoundBalance(p, mine.Count, mine.Sum(r => r.Recipients.Count(x => x != p && everyone.Contains(x))), rounds.Count(r => r.InvitedBy != p && everyone.Contains(r.InvitedBy) && r.Recipients.Contains(p)),
                mine.Count == 0 ? null : mine.Max(r => r.At));
        }).OrderByDescending(b => b.Net).ThenBy(b => b.ParticipantId)];
    }

    /// <summary>A quien más ha recibido y menos ha puesto; a igualdad, a quien hace más que no invita. Null si nadie debe nada.</summary>
    public static Guid? NextToPay(IReadOnlyCollection<RoundBalance> balances) =>
        balances.All(b => b.Net == 0) ? null : balances.OrderBy(b => b.Net).ThenBy(b => b.LastInvitedAt ?? DateTime.MinValue).ThenBy(b => b.ParticipantId).First().ParticipantId;
}
