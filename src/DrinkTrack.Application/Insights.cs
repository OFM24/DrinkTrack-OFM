using DrinkTrack.Domain.Achievements;
using DrinkTrack.Domain.Common;
using DrinkTrack.Domain.Consumptions;
using DrinkTrack.Domain.Drinks;
using DrinkTrack.Domain.Insights;
using DrinkTrack.Domain.Ports;

namespace DrinkTrack.Application;

public sealed record NightView(DateOnly Date, int Points, int Drinks, decimal StandardUnits, int Venues);
public sealed record StopView(Guid? VenueId, string? VenueName, DateTime From, DateTime To, int Points, IReadOnlyList<string> Drinks);
public sealed record RouteView(DateOnly Date, int Points, int Drinks, decimal StandardUnits, IReadOnlyList<StopView> Stops);
public sealed record SideView(PersonView Person, int Points, int Drinks, int Nights, string? FavoriteDrink, DrinkCategory? TopCategory, int RoundsPaidToOther, int EventsWon);
public sealed record HeadToHeadView(SideView Me, SideView Other, int SharedNights, IReadOnlyList<string> SharedVenues);
public sealed record WrappedView(int Year, int? Month, int Points, int Drinks, int Nights, decimal Liters, decimal StandardUnits, decimal Spent, string? TopDrink, int TopDrinkCount, string? TopVenue, PersonView? BestCompanion, int CompanionNights,
    IReadOnlyList<int> DrinksByMonth, IReadOnlyList<string> Achievements);

public class Insights(IConsumptionRepository consumptions, IRoundRepository rounds, IVenueRepository venues, IParticipantRepository participants, IAchievementRepository achievements, NightCalendar calendar)
{
    public async Task<IReadOnlyList<NightView>> NightsAsync(Me me, CancellationToken ct = default) =>
        [.. (await consumptions.FactsAsync(new([me.Id]), ct)).GroupBy(f => f.Night).OrderByDescending(g => g.Key.Value).Take(60)
            .Select(g => new NightView(g.Key.Value, g.Sum(f => f.Points), g.Sum(f => f.Quantity), g.Sum(f => f.StandardUnits), g.Select(f => f.VenueId).OfType<Guid>().Distinct().Count()))];

    public async Task<RouteView> RouteAsync(Me me, DateOnly date, CancellationToken ct = default)
    {
        var facts = await consumptions.FactsAsync(new([me.Id], new(date, date)), ct);
        var stops = NightRoute.Of(facts);
        var places = await venues.GetAsync([.. stops.Select(s => s.VenueId).OfType<Guid>().Distinct()], ct);
        return new(date, facts.Sum(f => f.Points), facts.Sum(f => f.Quantity), facts.Sum(f => f.StandardUnits), [.. stops.Select(s => new StopView(s.VenueId, s.VenueId is { } v ? places[v].NameFor(me.Id) : null, s.From, s.To,
            s.Drinks.Sum(d => d.Points), [.. s.Drinks.GroupBy(d => d.DrinkName).Select(g => g.Sum(d => d.Quantity) is > 1 and var n ? $"{n} × {g.Key}" : g.Key)]))]);
    }

    public async Task<HeadToHeadView> CompareAsync(Me me, Guid other, CancellationToken ct = default)
    {
        if (await participants.FindAsync(other, ct) is null) throw new NotFoundException("Esa persona no existe.");
        Guid[] both = [me.Id, other];
        var result = HeadToHeadComparisonService.Compare(me.Id, other, await consumptions.FactsAsync(new(both), ct), await rounds.FactsAsync(null, null, (me.Id, other), ct), await achievements.EventsWonAsync(both, ct));
        var (aliases, places) = (await participants.AliasesAsync(both, ct), await venues.GetAsync(result.SharedVenues, ct));
        return new(View(result.One), View(result.Other), result.SharedNights, [.. places.Values.Select(v => v.NameFor(me.Id)).Distinct().Order()]);

        SideView View(Side s) => new(new(s.ParticipantId, aliases.Alias(s.ParticipantId)), s.Points, s.Drinks, s.Nights, s.FavoriteDrink, s.TopCategory, s.RoundsPaidToOther, s.EventsWon);
    }

    public async Task<WrappedView> WrappedAsync(Me me, int year, int? month, CancellationToken ct = default)
    {
        var range = WrappedSummaryService.RangeOf(year, month);
        var s = WrappedSummaryService.Of(await consumptions.FactsAsync(new([me.Id], range), ct), await consumptions.CompanyAsync(me.Id, range, ct), await rounds.PaidAsync(me.Id, range, ct));
        var catalog = (await achievements.CatalogAsync(ct)).ToDictionary(a => a.Code, a => a.Name);
        var won = (await achievements.OfAsync(me.Id, ct)).Where(a => range.Contains(calendar.NightOf(a.UnlockedAt))).Select(a => catalog[a.Code]).Distinct().ToList();
        return new(year, month, s.Points, s.Drinks, s.Nights, s.Liters, s.StandardUnits, s.Spent, s.TopDrink, s.TopDrinkCount, s.TopVenueId is { } v ? (await venues.FindAsync(v, ct))?.NameFor(me.Id) : null,
            s.BestCompanion is { } c ? new(c.ParticipantId, (await participants.AliasesAsync([c.ParticipantId], ct)).Alias(c.ParticipantId)) : null, s.BestCompanion?.Nights ?? 0, s.DrinksByMonth, won);
    }
}
