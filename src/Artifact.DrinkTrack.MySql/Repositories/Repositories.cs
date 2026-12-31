using Artifact.DrinkTrack.MySql.Context;
using DrinkTrack.Domain.Achievements;
using DrinkTrack.Domain.Common;
using DrinkTrack.Domain.Drinks;
using DrinkTrack.Domain.Events;
using DrinkTrack.Domain.Groups;
using DrinkTrack.Domain.Participants;
using DrinkTrack.Domain.Ports;
using DrinkTrack.Domain.Rankings;
using DrinkTrack.Domain.Rounds;
using DrinkTrack.Domain.Venues;
using Microsoft.EntityFrameworkCore;

namespace Artifact.DrinkTrack.MySql.Repositories;

public class ParticipantRepository(DrinkTrackDbContext db) : IParticipantRepository
{
    public Task<Participant?> FindAsync(Guid id, CancellationToken ct = default) =>
        db.Participants.SingleOrDefaultAsync(p => p.Id == id, ct);

    public Task<Participant?> FindAsync(CoreUserId user, CancellationToken ct = default) =>
        db.Participants.SingleOrDefaultAsync(p => p.UserId == user, ct);

    public async Task<IReadOnlyDictionary<Guid, string>> AliasesAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default) =>
        ids.Count == 0
            ? new Dictionary<Guid, string>()
            : await db
                .Participants.Where(p => ids.Contains(p.Id))
                .Select(p => new { p.Id, p.Alias })
                .ToDictionaryAsync(p => p.Id, p => p.Alias, ct);

    public async Task<IReadOnlyDictionary<Guid, string>> EveryoneAsync(CancellationToken ct = default) =>
        await db.Participants.Select(p => new { p.Id, p.Alias }).ToDictionaryAsync(p => p.Id, p => p.Alias, ct);

    public void Add(Participant participant) => db.Participants.Add(participant);
}

public class AccessSessionRepository(DrinkTrackDbContext db) : IAccessSessionRepository
{
    public Task<AccessSession?> FindAsync(string hash, CancellationToken ct = default) =>
        db.AccessSessions.AsNoTracking().SingleOrDefaultAsync(s => s.Hash == hash, ct);

    public async Task AddAsync(AccessSession session, CancellationToken ct = default)
    {
        db.AccessSessions.Add(session);
        await db.SaveChangesAsync(ct);
    }

    public Task RemoveAsync(string hash, CancellationToken ct = default) =>
        db.AccessSessions.Where(s => s.Hash == hash).ExecuteDeleteAsync(ct);

    public async Task RemoveFromSsoAsync(string? ssoSession, CoreUserId? user, CancellationToken ct = default)
    {
        if (ssoSession is not null)
            await db.AccessSessions.Where(s => s.SsoSession == ssoSession).ExecuteDeleteAsync(ct);
        else if (user is not null)
            await db
                .AccessSessions.Where(s => db.Participants.Any(p => p.Id == s.ParticipantId && p.UserId == user))
                .ExecuteDeleteAsync(ct);
    }

    public Task RemoveExpiredAsync(DateTime nowUtc, CancellationToken ct = default) =>
        db.AccessSessions.Where(s => s.ExpiresAt <= nowUtc).ExecuteDeleteAsync(ct);
}

public class GroupRepository(DrinkTrackDbContext db) : IGroupRepository
{
    public Task<Group?> FindAsync(Guid id, CancellationToken ct = default) => db.Groups.SingleOrDefaultAsync(g => g.Id == id, ct);

    public Task<Group?> FindByCodeAsync(string code, CancellationToken ct = default) =>
        db.Groups.SingleOrDefaultAsync(g => g.InviteCode == code, ct);

    public async Task<IReadOnlyList<Group>> OfAsync(Guid participant, CancellationToken ct = default) =>
        await db.Groups.Where(g => g.Members.Any(m => m.ParticipantId == participant)).OrderBy(g => g.Name).ToListAsync(ct);

    public void Add(Group group) => db.Groups.Add(group);

    public void Remove(Group group) => db.Groups.Remove(group);
}

public class DrinkRepository(DrinkTrackDbContext db) : IDrinkRepository
{
    public async Task<IReadOnlyList<Drink>> ListAsync(bool includeArchived, CancellationToken ct = default) =>
        await db.Drinks.Where(d => includeArchived || d.ArchivedAt == null).OrderBy(d => d.Position).ThenBy(d => d.Name).ToListAsync(ct);

    public Task<Drink?> FindAsync(Guid id, CancellationToken ct = default) => db.Drinks.SingleOrDefaultAsync(d => d.Id == id, ct);

    public Task<Drink?> FindByFormatAsync(Guid formatId, CancellationToken ct = default) =>
        db.Drinks.SingleOrDefaultAsync(d => d.Formats.Any(f => f.Id == formatId), ct);

    public void Add(Drink drink) => db.Drinks.Add(drink);
}

public class VenueRepository(DrinkTrackDbContext db) : IVenueRepository
{
    public Task<Venue?> FindAsync(Guid id, CancellationToken ct = default) => db.Venues.SingleOrDefaultAsync(v => v.Id == id, ct);

    public Task<Venue?> FindByKeyAsync(string key, CancellationToken ct = default) => db.Venues.SingleOrDefaultAsync(v => v.Key == key, ct);

    public async Task<IReadOnlyList<Venue>> ListAsync(Guid viewer, CancellationToken ct = default) =>
        await db.Venues.Where(v => v.Type != VenueType.Home || v.CreatedBy == viewer).ToListAsync(ct);

    public async Task<IReadOnlyDictionary<Guid, Venue>> GetAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default) =>
        ids.Count == 0 ? new Dictionary<Guid, Venue>() : await db.Venues.Where(v => ids.Contains(v.Id)).ToDictionaryAsync(v => v.Id, ct);

    public void Add(Venue venue) => db.Venues.Add(venue);
}

public class MayoraltyRepository(DrinkTrackDbContext db) : IMayoraltyRepository
{
    public Task<Mayoralty?> CurrentAsync(Guid venue, CancellationToken ct = default) =>
        db.Mayoralties.SingleOrDefaultAsync(m => m.VenueId == venue && m.Until == null, ct);

    // Sin seguirlas: quien después cambie una en su turno debe leerla otra vez, no encontrarse esta copia.
    public async Task<IReadOnlyList<Mayoralty>> CurrentAsync(CancellationToken ct = default) =>
        await db.Mayoralties.AsNoTracking().Where(m => m.Until == null).ToListAsync(ct);

    public async Task<IReadOnlyList<Mayoralty>> HistoryAsync(Guid venue, int take, CancellationToken ct = default) =>
        await db
            .Mayoralties.Where(m => m.VenueId == venue)
            .OrderByDescending(m => m.Until == null)
            .ThenByDescending(m => m.Since)
            .ThenByDescending(m => m.Id)
            .Take(take)
            .ToListAsync(ct);

    public Task<bool> HasBeenMayorAsync(Guid participant, CancellationToken ct = default) =>
        db.Mayoralties.AnyAsync(m => m.HolderId == participant, ct);

    public void Add(Mayoralty mayoralty) => db.Mayoralties.Add(mayoralty);
}

public class EventRepository(DrinkTrackDbContext db) : IEventRepository
{
    public Task<DrinkingEvent?> FindAsync(Guid id, CancellationToken ct = default) => db.Events.SingleOrDefaultAsync(e => e.Id == id, ct);

    public async Task<IReadOnlyList<DrinkingEvent>> VisibleAsync(
        IReadOnlyCollection<Guid> groups,
        int take,
        CancellationToken ct = default
    ) =>
        await db
            .Events.Where(e => e.GroupId == null || groups.Contains(e.GroupId.Value))
            .OrderBy(e => e.ClosedAt != null)
            .ThenByDescending(e => e.StartsAt)
            .ThenBy(e => e.Id)
            .Take(take)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<DrinkingEvent>> OpenOfAsync(Guid participant, CancellationToken ct = default) =>
        await db.Events.Where(e => e.ClosedAt == null && e.Participants.Any(p => p.ParticipantId == participant)).ToListAsync(ct);

    public async Task<IReadOnlyList<DrinkingEvent>> ExpiredAsync(DateTime nowUtc, CancellationToken ct = default) =>
        await db.Events.Where(e => e.ClosedAt == null && e.EndsAt <= nowUtc).ToListAsync(ct);

    public async Task<IReadOnlyDictionary<Guid, DrinkingEvent>> GetAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default) =>
        ids.Count == 0
            ? new Dictionary<Guid, DrinkingEvent>()
            : await db.Events.Where(e => ids.Contains(e.Id)).ToDictionaryAsync(e => e.Id, ct);

    public void Add(DrinkingEvent drinkingEvent) => db.Events.Add(drinkingEvent);
}

public class RoundRepository(DrinkTrackDbContext db) : IRoundRepository
{
    public Task<Round?> FindAsync(Guid id, CancellationToken ct = default) => db.Rounds.SingleOrDefaultAsync(r => r.Id == id, ct);

    public async Task<IReadOnlyDictionary<Guid, Guid>> InvitersAsync(IReadOnlyCollection<Guid> rounds, CancellationToken ct = default) =>
        rounds.Count == 0
            ? new Dictionary<Guid, Guid>()
            : await db
                .Rounds.Where(r => rounds.Contains(r.Id))
                .Select(r => new { r.Id, r.InvitedBy })
                .ToDictionaryAsync(r => r.Id, r => r.InvitedBy, ct);

    public Task<DateTime?> LastRecordedAsync(Guid participant, Guid format, CancellationToken ct = default) =>
        db.Rounds.Where(r => r.InvitedBy == participant && r.FormatId == format).MaxAsync(r => (DateTime?)r.RecordedAt, ct);

    public Task<int> CountAsync(Guid participant, CancellationToken ct = default) =>
        db.Rounds.CountAsync(r => r.InvitedBy == participant, ct);

    public async Task<decimal> PaidAsync(Guid participant, NightRange range, CancellationToken ct = default) =>
        (
            await db
                .Rounds.Where(r => r.InvitedBy == participant && r.TotalCost != null)
                .Select(r => new { r.Night, r.TotalCost })
                .ToListAsync(ct)
        )
            .Where(r => range.Contains(r.Night))
            .Sum(r => r.TotalCost!.Amount);

    public async Task<IReadOnlyList<RoundFact>> FactsAsync(
        Guid? group,
        Guid? @event,
        (Guid One, Guid Other)? between,
        CancellationToken ct = default
    )
    {
        var query = db.Rounds.AsNoTracking();
        if (group is not null)
            query = query.Where(r => r.GroupId == group);
        if (@event is not null)
            query = query.Where(r => r.EventId == @event);
        if (between is var (one, other))
            query = query.Where(r =>
                r.InvitedBy == one && r.Recipients.Any(x => x.ParticipantId == other)
                || r.InvitedBy == other && r.Recipients.Any(x => x.ParticipantId == one)
            );
        return
        [
            .. (await query.ToListAsync(ct)).Select(r => new RoundFact(
                r.Id,
                r.InvitedBy,
                r.RecordedAt,
                [.. r.Recipients.Select(x => x.ParticipantId)]
            )),
        ];
    }

    public void Add(Round round) => db.Rounds.Add(round);

    public void Remove(Round round) => db.Rounds.Remove(round);
}

public class AchievementRepository(DrinkTrackDbContext db) : IAchievementRepository
{
    public async Task<IReadOnlyList<Achievement>> CatalogAsync(CancellationToken ct = default) =>
        await db.Achievements.AsNoTracking().OrderBy(a => a.Position).ToListAsync(ct);

    public async Task<IReadOnlyList<ParticipantAchievement>> OfAsync(Guid participant, CancellationToken ct = default) =>
        await db.Unlocked.AsNoTracking().Where(a => a.ParticipantId == participant).ToListAsync(ct);

    public async Task<IReadOnlyDictionary<Guid, int>> EventsWonAsync(
        IReadOnlyCollection<Guid> participants,
        CancellationToken ct = default
    ) =>
        await db
            .Unlocked.Where(a => a.Code == AchievementCodes.Mvp && participants.Contains(a.ParticipantId))
            .GroupBy(a => a.ParticipantId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Key, g => g.Count, ct);

    public void Add(ParticipantAchievement achievement) => db.Unlocked.Add(achievement);
}

public class NoticeRepository(DrinkTrackDbContext db) : INoticeRepository
{
    public void Add(Notice notice) => db.Notices.Add(notice);

    public async Task<IReadOnlyList<Notice>> LatestAsync(
        IReadOnlyCollection<Guid>? participants,
        IReadOnlyCollection<Guid> groups,
        DateTime? after,
        DateTime? before,
        int take,
        CancellationToken ct = default
    )
    {
        var query = db.Notices.AsNoTracking().Where(n => n.GroupId != null && groups.Contains(n.GroupId.Value) || n.GroupId == null);
        if (participants is not null)
            query = query.Where(n => n.GroupId != null || n.ParticipantId != null && participants.Contains(n.ParticipantId.Value));
        if (after is not null)
            query = query.Where(n => n.At >= after);
        if (before is not null)
            query = query.Where(n => n.At < before);
        return await query.OrderByDescending(n => n.At).ThenByDescending(n => n.Id).Take(take).ToListAsync(ct);
    }
}

public class LeadershipRepository(DrinkTrackDbContext db) : ILeadershipRepository
{
    public Task<RankingLeadership?> FindAsync(Guid? group, DateOnly month, CancellationToken ct = default) =>
        db.Leaderships.SingleOrDefaultAsync(l => l.GroupId == group && l.Month == month, ct);

    public void Add(RankingLeadership leadership) => db.Leaderships.Add(leadership);
}
