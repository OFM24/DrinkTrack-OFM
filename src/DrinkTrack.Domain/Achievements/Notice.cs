using DrinkTrack.Domain.Common;

namespace DrinkTrack.Domain.Achievements;

public enum NoticeKind
{
    Achievement,
    Mayor,
    Leader,
    Streak,
    EventClosed,
}

/// <summary>Algo que merece contarse en la actividad: un logro, un cambio de alcalde o de líder. Con grupo, solo lo ven sus miembros.</summary>
public class Notice
{
    private Notice() { }

    public Notice(NoticeKind kind, Guid? participantId, DateTime at) => (Kind, ParticipantId, At) = (kind, participantId, at.ToSecond());

    public Guid Id { get; private set; } = Guid.CreateVersion7();
    public NoticeKind Kind { get; private set; }
    public Guid? ParticipantId { get; private set; }
    public Guid? PreviousId { get; init; }
    public Guid? VenueId { get; init; }
    public Guid? GroupId { get; init; }
    public Guid? EventId { get; init; }
    public string? AchievementCode { get; init; }
    public int? Count { get; init; }
    public DateTime At { get; private set; }
}
