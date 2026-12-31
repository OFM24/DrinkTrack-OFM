using DrinkTrack.Domain.Ports;

namespace DrinkTrack.Application;

/// <param name="Before">Con qué fecha se pide lo anterior. Null si no hay más.</param>
public sealed record FeedView(IReadOnlyList<ConsumptionView> Consumptions, IReadOnlyList<NoticeView> Notices, DateTime? Before);

/// <summary>La actividad: lo que se ha tomado y lo que merece contarse, de lo más reciente a lo más antiguo.</summary>
public class Feed(
    IConsumptionRepository consumptions,
    INoticeRepository notices,
    IGroupRepository groups,
    Access access,
    ConsumptionViews consumptionViews,
    NoticeViews noticeViews
)
{
    private const int Page = 30;

    public async Task<FeedView> LatestAsync(Me me, Guid? group, Guid? @event, DateTime? before, CancellationToken ct = default)
    {
        var scope = await access.ScopeAsync(me, group, @event, ct);
        var latest = await consumptions.LatestAsync(new(scope.Participants, EventId: @event), before, Page, ct);
        DateTime? last = latest.Count >= Page ? latest[^1].ConsumedAt : null;
        var people = scope.Participants ?? scope.Event?.Participants.Select(p => p.ParticipantId).ToList();
        var mine = (await groups.OfAsync(me.Id, ct)).ToDictionary(g => g.Id, g => g.Name);
        var recent = await notices.LatestAsync(people, Readable(scope, mine.Keys), last, before, Page, ct);
        return new(await consumptionViews.OfAsync(me, latest, ct), await noticeViews.OfAsync(me, recent, mine, ct), last);
    }

    /// <summary>De qué grupos se enseñan los avisos privados: del que se mira, del que es el evento o, mirándolo todo, de los suyos.</summary>
    private static IReadOnlyCollection<Guid> Readable(Scope scope, IEnumerable<Guid> mine)
    {
        if (scope.Group is { } group)
            return [group.Id];
        if (scope.Event is { } party)
            return party.GroupId is { } owner ? [owner] : [];
        return [.. mine];
    }
}
