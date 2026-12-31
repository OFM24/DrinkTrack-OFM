namespace DrinkTrack.Domain.Consumptions;

/// <summary>Una parada: lo que se toma seguido en el mismo sitio. Volver a un bar es otra parada.</summary>
public sealed record RouteStop(Guid? VenueId, DateTime From, DateTime To, IReadOnlyList<ConsumptionFact> Drinks);

public static class NightRoute
{
    public static IReadOnlyList<RouteStop> Of(IEnumerable<ConsumptionFact> night)
    {
        var stops = new List<List<ConsumptionFact>>();
        foreach (var fact in night.OrderBy(f => f.ConsumedAt).ThenBy(f => f.Id))
            if (stops.Count > 0 && stops[^1][0].VenueId == fact.VenueId)
                stops[^1].Add(fact);
            else
                stops.Add([fact]);
        return [.. stops.Select(s => new RouteStop(s[0].VenueId, s[0].ConsumedAt, s[^1].ConsumedAt, s))];
    }
}
