using DrinkTrack.Domain.Achievements;
using DrinkTrack.Domain.Common;
using DrinkTrack.Domain.Consumptions;
using DrinkTrack.Domain.Drinks;
using DrinkTrack.Domain.Ports;

namespace DrinkTrack.Application;

public sealed record NoticeView(Guid Id, NoticeKind Kind, PersonView? Person, PersonView? Previous, string? VenueName, string? GroupName, Guid? EventId, string? EventName, string? AchievementName, int? Count, DateTime At);
/// <param name="Before">Con qué fecha se pide lo anterior. Null si no hay más.</param>
public sealed record FeedView(IReadOnlyList<ConsumptionView> Consumptions, IReadOnlyList<NoticeView> Notices, DateTime? Before);

public sealed record QuickFormat(Guid FormatId, string DrinkName, string FormatName, DrinkCategory Category, int Points);
public sealed record NamedView(Guid Id, string Name);
/// <summary>Lo necesario para apuntar en uno o dos toques.</summary>
public sealed record HomeView(IReadOnlyList<QuickFormat> Quick, QuickFormat? Last, NamedView? Venue, NamedView? Event, int TonightPoints, int TonightDrinks, LimitView Limit, Guid? DefaultGroupId);

public class Feed(IConsumptionRepository consumptions, IDrinkRepository drinks, IVenueRepository venues, IEventRepository events, IGroupRepository groups, IParticipantRepository participants, IAchievementRepository achievements, INoticeRepository notices,
    Access access, Profiles profiles, ConsumptionViews views, NightCalendar calendar, TimeProvider clock)
{
    private const int Page = 30;

    public async Task<FeedView> LatestAsync(Me me, Guid? group, Guid? @event, DateTime? before, CancellationToken ct = default)
    {
        var scope = await access.ScopeAsync(me, group, @event, ct);
        var latest = await consumptions.LatestAsync(new(scope.Participants, EventId: @event), before, Page, ct);
        var more = latest.Count >= Page;
        var people = scope.Participants ?? scope.Event?.Participants.Select(p => p.ParticipantId).ToList();
        var mine = (await groups.OfAsync(me.Id, ct)).ToDictionary(g => g.Id, g => g.Name);
        var recent = await notices.LatestAsync(people, scope.Group is { } g ? [g.Id] : scope.Event is { } e ? (e.GroupId is { } of ? [of] : []) : [.. mine.Keys], more ? latest[^1].ConsumedAt : null, before, Page, ct);
        return new(await views.OfAsync(me, latest, ct), await NoticesAsync(me, recent, mine, ct), more ? latest[^1].ConsumedAt : null);
    }

    public async Task<HomeView> HomeAsync(Me me, CancellationToken ct = default)
    {
        var now = clock.Now();
        var formats = (await drinks.ListAsync(false, ct)).SelectMany(d => d.Formats.Where(f => f.ArchivedAt is null).OrderBy(f => f.Position).Select(f => new QuickFormat(f.Id, d.Name, f.Name, d.Category, f.Points.Value))).ToList();
        var known = formats.ToDictionary(f => f.FormatId);
        var recent = await consumptions.FactsAsync(new([me.Id], new(calendar.NightOf(now).Value.AddDays(-QuickSuggestionService.HabitDays), calendar.NightOf(now).Value)), ct);
        // Sin costumbre aún: lo primero de cada tipo de bebida.
        var quick = QuickSuggestionService.Suggest(recent, formats.DistinctBy(f => f.Category).Select(f => f.FormatId), known.Keys.ToHashSet(), now);
        var venue = quick.VenueId is { } v ? await venues.FindAsync(v, ct) : null;
        var party = (await events.OpenOfAsync(me.Id, ct)).Where(e => e.Covers(me.Id, now)).MaxBy(e => (e.StartsAt, e.Id));
        var tonight = recent.Where(f => f.Night == calendar.NightOf(now)).ToList();
        return new([.. quick.FormatIds.Select(id => known[id])], quick.Last is { } last ? known.GetValueOrDefault(last.FormatId) : null, venue is { ArchivedAt: null } ? new(venue.Id, venue.NameFor(me.Id)) : null,
            party is null ? null : new(party.Id, party.Name), tonight.Sum(f => f.Points), tonight.Sum(f => f.Quantity), await profiles.LimitAsync(me.Id, ct), (await participants.GetAsync(me.Id, ct)).DefaultGroupId);
    }

    private async Task<IReadOnlyList<NoticeView>> NoticesAsync(Me me, IReadOnlyList<Notice> list, IReadOnlyDictionary<Guid, string> mine, CancellationToken ct)
    {
        if (list.Count == 0) return [];
        var aliases = await participants.AliasesAsync([.. list.SelectMany(n => new[] { n.ParticipantId, n.PreviousId }).OfType<Guid>().Distinct()], ct);
        var places = await venues.GetAsync([.. list.Select(n => n.VenueId).OfType<Guid>().Distinct()], ct);
        var parties = await events.GetAsync([.. list.Select(n => n.EventId).OfType<Guid>().Distinct()], ct);
        var catalog = (await achievements.CatalogAsync(ct)).ToDictionary(a => a.Code, a => a.Name);
        return [.. list.Select(n =>
        {
            var party = n.EventId is { } e && parties.TryGetValue(e, out var p) && (p.GroupId is null || mine.ContainsKey(p.GroupId.Value)) ? p : null;
            return new NoticeView(n.Id, n.Kind, Person(n.ParticipantId), Person(n.PreviousId), n.VenueId is { } v && places.TryGetValue(v, out var place) ? place.NameFor(me.Id) : null,
                n.GroupId is { } g ? mine.GetValueOrDefault(g) : null, party?.Id, party?.Name, n.AchievementCode is { } code ? catalog.GetValueOrDefault(code) : null, n.Count, n.At);
        })];

        PersonView? Person(Guid? id) => id is { } x ? new(x, aliases.Alias(x)) : null;
    }
}
