using DrinkTrack.Domain.Consumptions;
using DrinkTrack.Domain.Drinks;
using DrinkTrack.Domain.Ports;

namespace DrinkTrack.Application;

public sealed record ReactionView(ReactionType Type, int Count, bool Mine);

/// <param name="IsVenuePrivate">Es la casa de otra persona: no se puede abrir.</param>
public sealed record ConsumptionView(
    Guid Id,
    PersonView Person,
    bool IsMine,
    Guid FormatId,
    string DrinkName,
    string FormatName,
    DrinkCategory Category,
    int Quantity,
    int Points,
    decimal StandardUnits,
    decimal? Price,
    DateTime ConsumedAt,
    Guid? VenueId,
    string? VenueName,
    bool IsVenuePrivate,
    string? EventName,
    Guid? RoundId,
    PersonView? InvitedBy,
    IReadOnlyList<ReactionView> Reactions,
    Guid? PhotoId
);

/// <summary>Completa las consumiciones con los nombres que puede ver quien pregunta.</summary>
public class ConsumptionViews(
    IParticipantRepository participants,
    IVenueRepository venues,
    IEventRepository events,
    IGroupRepository groups,
    IRoundRepository rounds
)
{
    public async Task<IReadOnlyList<ConsumptionView>> OfAsync(Me me, IReadOnlyList<Consumption> list, CancellationToken ct = default)
    {
        if (list.Count == 0)
            return [];
        var inviters = await rounds.InvitersAsync(Ids(c => c.RoundId), ct);
        var aliases = await participants.AliasesAsync([.. list.Select(c => c.ParticipantId).Concat(inviters.Values).Distinct()], ct);
        var places = await venues.GetAsync(Ids(c => c.VenueId), ct);
        var parties = await events.GetAsync(Ids(c => c.EventId), ct);
        var mine = parties.Values.Any(e => e.GroupId is not null)
            ? (await groups.OfAsync(me.Id, ct)).Select(g => (Guid?)g.Id).ToHashSet()
            : [];
        return [.. list.Select(View)];

        ConsumptionView View(Consumption c)
        {
            var isMine = c.ParticipantId == me.Id;
            var place = c.VenueId is { } v ? places.GetValueOrDefault(v) : null;
            var party = c.EventId is { } e ? parties.GetValueOrDefault(e) : null;
            if (party?.GroupId is { } group && !mine.Contains(group))
                party = null;
            return new(
                c.Id,
                new(c.ParticipantId, aliases.Alias(c.ParticipantId)),
                isMine,
                c.FormatId,
                c.DrinkName,
                c.FormatName,
                c.Category,
                c.Quantity,
                c.PointsAwarded,
                c.StandardUnits,
                isMine ? c.UnitPrice?.Amount : null, // Lo que gasta cada uno es cosa suya.
                c.ConsumedAt,
                c.VenueId,
                place?.NameFor(me.Id),
                place?.IsPrivateFor(me.Id) == true,
                party?.Name,
                c.RoundId,
                c.RoundId is { } r && inviters.TryGetValue(r, out var by) ? new(by, aliases.Alias(by)) : null,
                Reactions(c),
                c.PhotoId
            );
        }

        IReadOnlyList<ReactionView> Reactions(Consumption c) =>
            [
                .. c
                    .Reactions.GroupBy(x => x.Type)
                    .OrderBy(g => g.Key)
                    .Select(g => new ReactionView(g.Key, g.Count(), g.Any(x => x.ParticipantId == me.Id))),
            ];

        IReadOnlyCollection<Guid> Ids(Func<Consumption, Guid?> id) => [.. list.Select(id).OfType<Guid>().Distinct()];
    }
}
