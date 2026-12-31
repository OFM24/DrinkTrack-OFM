using DrinkTrack.Domain.Achievements;
using DrinkTrack.Domain.Ports;

namespace DrinkTrack.Application;

public sealed record NoticeView(
    Guid Id,
    NoticeKind Kind,
    PersonView? Person,
    PersonView? Previous,
    string? VenueName,
    string? GroupName,
    Guid? EventId,
    string? EventName,
    string? AchievementName,
    int? Count,
    DateTime At
);

/// <summary>Completa los avisos con los nombres que puede ver quien pregunta.</summary>
public class NoticeViews(
    IParticipantRepository participants,
    IVenueRepository venues,
    IEventRepository events,
    IAchievementRepository achievements
)
{
    /// <param name="groups">Los nombres de sus grupos.</param>
    public async Task<IReadOnlyList<NoticeView>> OfAsync(
        Me me,
        IReadOnlyList<Notice> list,
        IReadOnlyDictionary<Guid, string> groups,
        CancellationToken ct = default
    )
    {
        if (list.Count == 0)
            return [];
        var aliases = await participants.AliasesAsync(Ids(n => n.ParticipantId, n => n.PreviousId), ct);
        var places = await venues.GetAsync(Ids(n => n.VenueId), ct);
        var parties = await events.GetAsync(Ids(n => n.EventId), ct);
        var catalog = (await achievements.CatalogAsync(ct)).ToDictionary(a => a.Code, a => a.Name);
        return [.. list.Select(View)];

        NoticeView View(Notice n)
        {
            var place = n.VenueId is { } v ? places.GetValueOrDefault(v) : null;
            var party = n.EventId is { } e ? parties.GetValueOrDefault(e) : null;
            if (party?.GroupId is { } hidden && !groups.ContainsKey(hidden))
                party = null;
            return new(
                n.Id,
                n.Kind,
                Person(n.ParticipantId),
                Person(n.PreviousId),
                place?.NameFor(me.Id),
                n.GroupId is { } g ? groups.GetValueOrDefault(g) : null,
                party?.Id,
                party?.Name,
                n.AchievementCode is { } code ? catalog.GetValueOrDefault(code) : null,
                n.Count,
                n.At
            );
        }

        PersonView? Person(Guid? id) => id is { } x ? new(x, aliases.Alias(x)) : null;

        IReadOnlyCollection<Guid> Ids(params Func<Notice, Guid?>[] of) => [.. of.SelectMany(list.Select).OfType<Guid>().Distinct()];
    }
}
