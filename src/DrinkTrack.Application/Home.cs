using DrinkTrack.Domain.Common;
using DrinkTrack.Domain.Consumptions;
using DrinkTrack.Domain.Drinks;
using DrinkTrack.Domain.Events;
using DrinkTrack.Domain.Ports;

namespace DrinkTrack.Application;

public sealed record QuickFormat(Guid FormatId, string DrinkName, string FormatName, DrinkCategory Category, int Points);

public sealed record NamedView(Guid Id, string Name);

/// <summary>Lo necesario para apuntar en uno o dos toques.</summary>
public sealed record HomeView(
    IReadOnlyList<QuickFormat> Quick,
    QuickFormat? Last,
    NamedView? Venue,
    NamedView? Event,
    int TonightPoints,
    int TonightDrinks,
    LimitView Limit,
    Guid? DefaultGroupId
);

/// <summary>La portada de cada uno.</summary>
public class Home(
    IConsumptionRepository consumptions,
    IDrinkRepository drinks,
    IVenueRepository venues,
    IEventRepository events,
    IParticipantRepository participants,
    Limits limits,
    NightCalendar calendar,
    TimeProvider clock
)
{
    public async Task<HomeView> GetAsync(Me me, CancellationToken ct = default)
    {
        var now = clock.Now();
        var night = calendar.NightOf(now);
        var formats = (await drinks.ListAsync(false, ct)).SelectMany(Available).ToList();
        var known = formats.ToDictionary(f => f.FormatId);
        var recent = await consumptions.FactsAsync(
            new([me.Id], new(night.Value.AddDays(-QuickSuggestionService.HabitDays), night.Value)),
            ct
        );
        // Sin costumbre aún: lo primero de cada tipo de bebida.
        var popular = formats.DistinctBy(f => f.Category).Select(f => f.FormatId);
        var quick = QuickSuggestionService.Suggest(recent, popular, known.Keys.ToHashSet(), now);
        var party = DrinkingEvent.CountingFor(me.Id, now, await events.OpenOfAsync(me.Id, ct));
        var tonight = recent.Where(f => f.Night == night).ToList();
        return new(
            [.. quick.FormatIds.Select(id => known[id])],
            quick.Last is { } last ? known.GetValueOrDefault(last.FormatId) : null,
            await VenueAsync(me, quick.VenueId, ct),
            party is null ? null : new(party.Id, party.Name),
            tonight.Sum(f => f.Points),
            tonight.Sum(f => f.Quantity),
            await limits.OfAsync(me.Id, ct),
            (await participants.GetAsync(me.Id, ct)).DefaultGroupId
        );
    }

    private static IEnumerable<QuickFormat> Available(Drink d) =>
        d
            .Formats.Where(f => f.ArchivedAt is null)
            .OrderBy(f => f.Position)
            .Select(f => new QuickFormat(f.Id, d.Name, f.Name, d.Category, f.Points.Value));

    private async Task<NamedView?> VenueAsync(Me me, Guid? id, CancellationToken ct) =>
        id is { } v && await venues.FindAsync(v, ct) is { ArchivedAt: null } venue ? new(venue.Id, venue.NameFor(me.Id)) : null;
}
