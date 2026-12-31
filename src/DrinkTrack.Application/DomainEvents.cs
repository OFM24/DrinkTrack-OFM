using DrinkTrack.Domain.Achievements;
using DrinkTrack.Domain.Common;
using DrinkTrack.Domain.Consumptions;
using DrinkTrack.Domain.Events;
using DrinkTrack.Domain.Participants;
using DrinkTrack.Domain.Ports;
using DrinkTrack.Domain.Rankings;
using DrinkTrack.Domain.Rounds;
using DrinkTrack.Domain.Venues;
using Microsoft.Extensions.Logging;

namespace DrinkTrack.Application;

/// <summary>Recibe juntos los eventos de un guardado: una ronda de diez recalcula el alcalde del bar una vez, no diez.</summary>
public interface IDomainEventHandler
{
    Task HandleAsync(IReadOnlyList<IDomainEvent> events, CancellationToken ct = default);
}

public class DomainEventDispatcher(IEnumerable<IDomainEventHandler> handlers) : IDomainEventDispatcher
{
    public async Task DispatchAsync(IReadOnlyList<IDomainEvent> events, CancellationToken ct = default)
    {
        foreach (var handler in handlers)
            await handler.HandleAsync(events, ct);
    }
}

/// <summary>Qué ha cambiado en las consumiciones, contando cómo estaba y cómo queda.</summary>
internal static class Touched
{
    public static HashSet<Guid> People(IEnumerable<IDomainEvent> events) =>
        [
            .. events
                .Select(e =>
                    e switch
                    {
                        ConsumptionRecorded x => x.ParticipantId,
                        ConsumptionCorrected x => x.ParticipantId,
                        ConsumptionDeleted x => x.ParticipantId,
                        _ => (Guid?)null,
                    }
                )
                .OfType<Guid>(),
        ];

    public static HashSet<Guid> Venues(IEnumerable<IDomainEvent> events) =>
        [
            .. events
                .SelectMany(e =>
                    e switch
                    {
                        ConsumptionRecorded x => [x.VenueId],
                        ConsumptionCorrected x => [x.OldVenueId, x.VenueId],
                        ConsumptionDeleted x => new[] { x.VenueId },
                        _ => [],
                    }
                )
                .OfType<Guid>(),
        ];

    public static HashSet<LogicalNightDate> Nights(IEnumerable<IDomainEvent> events) =>
        [
            .. events.SelectMany(e =>
                e switch
                {
                    ConsumptionRecorded x => [x.Night],
                    ConsumptionCorrected x => [x.OldNight, x.Night],
                    ConsumptionDeleted x => new[] { x.Night },
                    _ => [],
                }
            ),
        ];
}

public class UpdateStreaks(
    IParticipantRepository participants,
    IConsumptionRepository consumptions,
    NightCalendar calendar,
    TimeProvider clock
) : IDomainEventHandler
{
    public async Task HandleAsync(IReadOnlyList<IDomainEvent> events, CancellationToken ct = default)
    {
        var today = calendar.NightOf(clock.Now());
        foreach (var id in Touched.People(events))
        {
            var nights = await consumptions.NightsAsync(id, ct);
            (await participants.GetAsync(id, ct)).UpdateStreaks(
                StreakCalculatorService.Daily(nights, today),
                StreakCalculatorService.Weekends(nights, today)
            );
        }
    }
}

public class UpdateMayors(MayorKeeper keeper) : IDomainEventHandler
{
    public async Task HandleAsync(IReadOnlyList<IDomainEvent> events, CancellationToken ct = default)
    {
        foreach (var venue in Touched.Venues(events))
            await keeper.RefreshAsync(venue, ct);
    }
}

/// <summary>El líder del mes, entre todos y en cada grupo de quien ha apuntado algo.</summary>
public class UpdateLeaders(
    IConsumptionRepository consumptions,
    IGroupRepository groups,
    ILeadershipRepository leaderships,
    NightCalendar calendar,
    TimeProvider clock
) : IDomainEventHandler
{
    public async Task HandleAsync(IReadOnlyList<IDomainEvent> events, CancellationToken ct = default)
    {
        var month = calendar.RangeOf(TimePeriod.Month, clock.Now());
        if (!Touched.Nights(events).Any(month.Contains))
            return;
        var scopes = new Dictionary<Guid, IReadOnlyCollection<Guid>?> { [Guid.Empty] = null };
        foreach (var person in Touched.People(events))
        foreach (var group in await groups.OfAsync(person, ct))
            scopes[group.Id] = [.. group.Members.Select(m => m.ParticipantId)];
        foreach (var (id, people) in scopes)
        {
            Guid? group = id == Guid.Empty ? null : id;
            if (RankingDomainService.Order(await consumptions.TallyAsync(new(people, month), ct)).FirstOrDefault() is not { } first)
                continue;
            if (await leaderships.FindAsync(group, month.From!.Value, ct) is { } leadership)
                leadership.Update(first.ParticipantId);
            else
                leaderships.Add(new(group, month.From.Value, first.ParticipantId));
        }
    }
}

/// <summary>Da los logros que falten. Repetirlo no da nada dos veces.</summary>
public class GrantAchievements(
    IConsumptionRepository consumptions,
    IRoundRepository rounds,
    IMayoraltyRepository mayoralties,
    IAchievementRepository achievements,
    NightCalendar calendar,
    TimeProvider clock
) : IDomainEventHandler
{
    public async Task HandleAsync(IReadOnlyList<IDomainEvent> events, CancellationToken ct = default)
    {
        var triggers = events
            .OfType<ConsumptionRecorded>()
            .GroupBy(e => e.ParticipantId)
            .ToDictionary(g => g.Key, g => g.Last().ConsumptionId);
        var won = events.OfType<DrinkingEventClosed>().Where(e => e.MvpId is not null).ToLookup(e => e.MvpId!.Value, e => e.EventId);
        var people = triggers
            .Keys.Concat(events.OfType<ConsumptionCorrected>().Select(e => e.ParticipantId))
            .Concat(events.OfType<RoundRecorded>().Select(e => e.InvitedBy))
            .Concat(events.OfType<VenueMayorChanged>().Select(e => e.MayorId))
            .Concat(won.Select(w => w.Key));
        foreach (var person in people.ToHashSet())
        {
            var owned = (await achievements.OfAsync(person, ct)).Select(a => a.Key).ToHashSet();
            var evidence = await EvidenceAsync(person, owned, [.. won[person]], ct);
            foreach (var key in AchievementEvaluationService.Evaluate(evidence, owned, calendar))
            {
                Guid? consumption = triggers.TryGetValue(person, out var trigger) ? trigger : null;
                Guid? party = Guid.TryParse(key.Context, out var context) ? context : null;
                achievements.Add(new(person, key, consumption, party, clock.Now()));
            }
        }
    }

    private async Task<AchievementEvidence> EvidenceAsync(
        Guid person,
        IReadOnlySet<AchievementKey> owned,
        IReadOnlyCollection<Guid> won,
        CancellationToken ct
    )
    {
        IReadOnlyList<ConsumptionFact> facts = AchievementEvaluationService.NeedsHistory(owned)
            ? await consumptions.FactsAsync(new([person]), ct)
            : [];
        var weekends = StreakCalculatorService.Weekends(facts.Select(f => f.Night), calendar.NightOf(clock.Now()));
        return new(facts, await rounds.CountAsync(person, ct), weekends, await mayoralties.HasBeenMayorAsync(person, ct), won);
    }
}

/// <summary>Lo que se cuenta en la actividad.</summary>
public class PublishNotices(INoticeRepository notices, IEventRepository parties, TimeProvider clock) : IDomainEventHandler
{
    public async Task HandleAsync(IReadOnlyList<IDomainEvent> events, CancellationToken ct = default)
    {
        var now = clock.Now();
        foreach (var e in events)
        {
            var notice = e switch
            {
                // El de un evento de grupo lleva su grupo: su nombre es privado.
                AchievementUnlocked x => new Notice(NoticeKind.Achievement, x.ParticipantId, now)
                {
                    AchievementCode = x.Code,
                    EventId = x.EventId,
                    GroupId = x.EventId is { } id ? (await parties.FindAsync(id, ct))?.GroupId : null,
                },
                VenueMayorChanged x => new Notice(NoticeKind.Mayor, x.MayorId, now) { VenueId = x.VenueId, PreviousId = x.PreviousId },
                RankingLeaderChanged x => new Notice(NoticeKind.Leader, x.LeaderId, now) { GroupId = x.GroupId, PreviousId = x.PreviousId },
                StreakMilestoneReached x => new Notice(NoticeKind.Streak, x.ParticipantId, now) { Count = x.Weekends },
                DrinkingEventClosed x => new Notice(NoticeKind.EventClosed, x.MvpId, now) { EventId = x.EventId, GroupId = x.GroupId },
                _ => null,
            };
            if (notice is not null)
                notices.Add(notice);
        }
    }
}

/// <summary>Deja rastro de lo ocurrido, sin decir quién ni qué bebió.</summary>
public class LogDomainEvents(ILogger<LogDomainEvents> log) : IDomainEventHandler
{
    public Task HandleAsync(IReadOnlyList<IDomainEvent> events, CancellationToken ct = default)
    {
        foreach (var group in events.GroupBy(e => e.GetType().Name))
            log.LogInformation("Evento {Event} ({Count})", group.Key, group.Count());
        return Task.CompletedTask;
    }
}
