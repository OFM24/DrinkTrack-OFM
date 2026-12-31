using DrinkTrack.Domain.Common;
using DrinkTrack.Domain.Consumptions;
using DrinkTrack.Domain.Ports;
using DrinkTrack.Domain.Rankings;
using DrinkTrack.Domain.Venues;

namespace DrinkTrack.Application;

public sealed record VenueData(string Name, VenueType Type, string? Locality = null, decimal? Latitude = null, decimal? Longitude = null)
{
    internal VenueDetails ToDetails() =>
        new(
            Name,
            Type,
            Locality,
            (Latitude, Longitude) switch
            {
                ({ } lat, { } lon) => new GeoCoordinates(lat, lon),
                (null, null) => null,
                _ => throw new DomainException("Faltan coordenadas: hacen falta la latitud y la longitud."),
            }
        );
}

public sealed record MayorView(PersonView Person, int Points, DateTime Since, DateTime? Until);

/// <param name="Visits">Jornadas en las que ha estado quien pregunta.</param>
public sealed record VenueView(
    Guid Id,
    string Name,
    VenueType Type,
    string? Locality,
    decimal? Latitude,
    decimal? Longitude,
    bool Archived,
    bool CanEdit,
    MayorView? Mayor,
    int Visits,
    DateTime? LastVisit
);

public sealed record VenueDetail(VenueView Venue, int WindowDays, IReadOnlyList<RankingRow> Ranking, IReadOnlyList<MayorView> Mayors);

public class VenueDirectory(
    IVenueRepository venues,
    IMayoraltyRepository mayoralties,
    IConsumptionRepository consumptions,
    IParticipantRepository participants,
    Rankings rankings,
    IUnitOfWork unit,
    NightCalendar calendar,
    TimeProvider clock
)
{
    /// <summary>Primero donde ha estado hace menos: es lo que se busca al apuntar.</summary>
    public async Task<IReadOnlyList<VenueView>> ListAsync(Me me, CancellationToken ct = default)
    {
        var mine = await MineAsync(me, null, ct);
        var mayors = (await mayoralties.CurrentAsync(ct)).ToDictionary(m => m.VenueId);
        var aliases = await participants.AliasesAsync([.. mayors.Values.Select(m => m.HolderId).Distinct()], ct);
        return
        [
            .. (await venues.ListAsync(me.Id, ct))
                .Select(v => View(me, v, mayors.GetValueOrDefault(v.Id), aliases, mine[v.Id]))
                .OrderByDescending(v => v.LastVisit)
                .ThenBy(v => v.Name),
        ];
    }

    public async Task<VenueDetail> GetAsync(Me me, Guid id, CancellationToken ct = default)
    {
        var venue = await FindAsync(me, id, ct);
        var history = venue.Type == VenueType.Home ? [] : await mayoralties.HistoryAsync(id, 20, ct);
        var aliases = await participants.AliasesAsync([.. history.Select(m => m.HolderId).Distinct()], ct);
        return new(
            View(me, venue, history.FirstOrDefault(m => m.Until is null), aliases, (await MineAsync(me, id, ct))[id]),
            VenueMayorService.WindowDays,
            await rankings.RowsAsync(me, new(VenueId: id, Range: MayorKeeper.Window(calendar, clock.Now())), ct),
            [.. history.Select(m => View(m, aliases))]
        );
    }

    /// <summary>Si ya está, aunque se escriba distinto, devuelve el que había.</summary>
    public async Task<VenueView> CreateAsync(Me me, VenueData data, CancellationToken ct = default)
    {
        var details = data.ToDetails();
        var venue = await venues.FindByKeyAsync(Venue.KeyOf(me.Id, details), ct);
        if (venue is null)
        {
            venue = new Venue(me.Id, details);
            venues.Add(venue);
            try
            {
                await unit.SaveAsync(ct);
            }
            catch (ConflictException)
            {
                venue = await venues.FindByKeyAsync(Venue.KeyOf(me.Id, details), ct)
                    ?? throw new ConflictException("No se ha podido crear el local. Prueba otra vez.");
            }
        }
        if (venue.ArchivedAt is not null)
            throw new DomainException($"«{venue.Name}» está archivado. Pide a un administrador que lo recupere.");
        return View(me, venue, null, new Dictionary<Guid, string>(), []);
    }

    public Task EditAsync(Me me, Guid id, VenueData data, CancellationToken ct = default) =>
        ChangeAsync(me, id, v => v.Edit(me.Id, me.IsAdmin, data.ToDetails()), ct);

    public Task ArchiveAsync(Me me, Guid id, bool archived, CancellationToken ct = default) =>
        ChangeAsync(
            me,
            id,
            v =>
            {
                if (archived)
                    v.Archive(me.IsAdmin, clock.Now());
                else
                    v.Restore(me.IsAdmin);
            },
            ct
        );

    private async Task ChangeAsync(Me me, Guid id, Action<Venue> change, CancellationToken ct)
    {
        change(await FindAsync(me, id, ct));
        await unit.SaveUniqueAsync("Ya hay un local con ese nombre en esa localidad.", ct);
    }

    private async Task<Venue> FindAsync(Me me, Guid id, CancellationToken ct) =>
        await venues.FindAsync(id, ct) is { } v && (v.Type != VenueType.Home || v.CreatedBy == me.Id)
            ? v
            : throw new NotFoundException("El local no existe.");

    private async Task<ILookup<Guid, ConsumptionFact>> MineAsync(Me me, Guid? venue, CancellationToken ct) =>
        (await consumptions.FactsAsync(new([me.Id], VenueId: venue), ct)).Where(f => f.VenueId is not null).ToLookup(f => f.VenueId!.Value);

    private static VenueView View(
        Me me,
        Venue v,
        Mayoralty? mayor,
        IReadOnlyDictionary<Guid, string> aliases,
        IEnumerable<ConsumptionFact> mine
    ) =>
        new(
            v.Id,
            v.Name,
            v.Type,
            v.Locality,
            v.Coordinates?.Latitude,
            v.Coordinates?.Longitude,
            v.ArchivedAt is not null,
            me.IsAdmin || v.CreatedBy == me.Id,
            mayor is null ? null : View(mayor, aliases),
            mine.Select(f => f.Night).Distinct().Count(),
            mine.Select(f => (DateTime?)f.ConsumedAt).Max()
        );

    private static MayorView View(Mayoralty m, IReadOnlyDictionary<Guid, string> aliases) =>
        new(new(m.HolderId, aliases.Alias(m.HolderId)), m.Points, m.Since, m.Until);
}

/// <summary>Mantiene al alcalde de cada local.</summary>
public class MayorKeeper(
    IVenueRepository venues,
    IMayoraltyRepository mayoralties,
    IConsumptionRepository consumptions,
    NightCalendar calendar,
    TimeProvider clock
)
{
    public static NightRange Window(NightCalendar calendar, DateTime nowUtc)
    {
        var tonight = calendar.NightOf(nowUtc).Value;
        return new(tonight.AddDays(1 - VenueMayorService.WindowDays), tonight);
    }

    public async Task RefreshAsync(Guid venueId, CancellationToken ct = default)
    {
        if (await venues.FindAsync(venueId, ct) is not { } venue)
            return;
        var (current, now) = (await mayoralties.CurrentAsync(venueId, ct), clock.Now());
        // Una casa no se disputa.
        IReadOnlyList<Tally> tallies =
            venue.Type == VenueType.Home ? [] : await consumptions.TallyAsync(new(VenueId: venueId, Range: Window(calendar, now)), ct);
        var elected = VenueMayorService.Elect(tallies, current?.HolderId);
        if (elected is not null && elected.ParticipantId == current?.HolderId)
        {
            current.Update(elected.Points);
            return;
        }
        current?.End(now);
        if (elected is not null)
            mayoralties.Add(new(venueId, elected.ParticipantId, elected.Points, current?.HolderId, now));
    }
}
