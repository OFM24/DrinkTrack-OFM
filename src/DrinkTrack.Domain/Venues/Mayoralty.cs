using DrinkTrack.Domain.Common;
using DrinkTrack.Domain.Rankings;

namespace DrinkTrack.Domain.Venues;

public sealed record VenueMayorChanged(Guid VenueId, Guid MayorId, Guid? PreviousId) : IDomainEvent;

/// <summary>El tiempo que alguien es alcalde de un local. La vigente no tiene fin.</summary>
public class Mayoralty : AggregateRoot
{
    private Mayoralty() { }

    public Mayoralty(Guid venueId, Guid holderId, int points, Guid? previousId, DateTime nowUtc)
    {
        (VenueId, HolderId, Points, Since) = (venueId, holderId, points, nowUtc.ToSecond());
        Raise(new VenueMayorChanged(venueId, holderId, previousId));
    }

    public Guid VenueId { get; private set; }
    public Guid HolderId { get; private set; }
    public int Points { get; private set; }
    public DateTime Since { get; private set; }
    public DateTime? Until { get; private set; }

    public void Update(int points) => Points = points;

    public void End(DateTime nowUtc) => Until = nowUtc.ToSecond() is var end && end < Since ? Since : end;
}

public static class VenueMayorService
{
    public const int WindowDays = 90;

    /// <summary>Quien más puntos lleva en el local. A igualdad, sigue el que estaba: para quitarle el puesto hay que superarlo.</summary>
    public static Tally? Elect(IReadOnlyCollection<Tally> tallies, Guid? current)
    {
        var first = RankingDomainService.Order(tallies).FirstOrDefault();
        return tallies.FirstOrDefault(t => t.ParticipantId == current) is { } holder && holder.Points == first!.Points ? holder : first;
    }
}
