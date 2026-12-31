using DrinkTrack.Domain.Events;
using DrinkTrack.Domain.Ports;

namespace DrinkTrack.Application;

public sealed record SummaryView(
    PersonView? Mvp,
    int MvpPoints,
    int Participants,
    int Drinks,
    decimal Liters,
    decimal StandardUnits,
    string? StarDrink,
    int? PeakHour,
    string? TopVenue
);

public sealed record EventView(
    Guid Id,
    string Name,
    Guid? GroupId,
    string? GroupName,
    EventStatus Status,
    DateTime StartsAt,
    DateTime EndsAt,
    DateTime? ClosedAt,
    bool Joined,
    bool CanManage,
    IReadOnlyList<PersonView> Participants,
    SummaryView? Summary
);

/// <summary>Completa los eventos con nombres y con lo que puede hacer quien pregunta.</summary>
public class EventViews(IGroupRepository groups, IParticipantRepository participants, IVenueRepository venues, TimeProvider clock)
{
    public async Task<IReadOnlyList<EventView>> OfAsync(Me me, IReadOnlyList<DrinkingEvent> list, CancellationToken ct = default)
    {
        var now = clock.Now();
        var mine = (await groups.OfAsync(me.Id, ct)).ToDictionary(g => g.Id);
        var people = list.SelectMany(e => e.Participants.Select(p => p.ParticipantId).Append(e.Summary?.MvpId ?? Guid.Empty));
        var aliases = await participants.AliasesAsync([.. people.Distinct()], ct);
        var places = await venues.GetAsync([.. list.Select(e => e.Summary?.TopVenueId).OfType<Guid>().Distinct()], ct);
        return [.. list.Select(View)];

        EventView View(DrinkingEvent e)
        {
            // Puede faltar si le acaban de sacar de él: aún se le contesta, pero ya no manda.
            var group = e.GroupId is { } g ? mine.GetValueOrDefault(g) : null;
            return new(
                e.Id,
                e.Name,
                e.GroupId,
                group?.Name,
                e.StatusAt(now),
                e.StartsAt,
                e.EndsAt,
                e.ClosedAt,
                e.Has(me.Id),
                e.CreatedBy == me.Id || group?.IsAdmin(me.Id) == true,
                [.. e.Participants.Select(p => Person(p.ParticipantId)).OrderBy(p => p.Alias)],
                e.Summary is { } s ? Summary(s) : null
            );
        }

        SummaryView Summary(EventSummary s)
        {
            var place = s.TopVenueId is { } v ? places.GetValueOrDefault(v) : null;
            return new(
                s.MvpId is { } mvp ? Person(mvp) : null,
                s.MvpPoints,
                s.Participants,
                s.Drinks,
                s.Liters,
                s.StandardUnits,
                s.StarDrink,
                s.PeakHour,
                place?.NameFor(me.Id)
            );
        }

        PersonView Person(Guid id) => new(id, aliases.Alias(id));
    }
}
