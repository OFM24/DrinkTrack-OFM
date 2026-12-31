using Artifact.DrinkTrack.MySql.Context;
using DrinkTrack.Domain.Common;
using DrinkTrack.Domain.Consumptions;
using DrinkTrack.Domain.Ports;
using DrinkTrack.Domain.Rankings;
using Microsoft.EntityFrameworkCore;

namespace Artifact.DrinkTrack.MySql.Repositories;

public class ConsumptionRepository(DrinkTrackDbContext db) : IConsumptionRepository
{
    public Task<Consumption?> FindAsync(Guid id, CancellationToken ct = default) =>
        db.Consumptions.SingleOrDefaultAsync(c => c.Id == id, ct);

    public async Task<IReadOnlyList<Consumption>> OfRoundAsync(Guid round, CancellationToken ct = default) =>
        await db.Consumptions.Where(c => c.RoundId == round).ToListAsync(ct);

    public async Task<IReadOnlyList<Consumption>> LatestAsync(FactFilter filter, DateTime? before, int take, CancellationToken ct = default)
    {
        var rows = Filtered(filter);
        if (before is not null)
            rows = rows.Where(r => r.ConsumedAt < before);
        var latest = await rows.OrderByDescending(r => r.ConsumedAt)
            .ThenByDescending(r => r.Id)
            .Take(take)
            .Select(r => new { r.Id, r.ConsumedAt })
            .ToListAsync(ct);
        if (latest.Count == 0)
            return [];
        // Las de la misma ronda llevan la misma hora: si el corte cae en medio, se traen todas para no perder ninguna en la página siguiente.
        var last = latest[^1].ConsumedAt;
        var ids = latest.Select(r => r.Id).Union(await rows.Where(r => r.ConsumedAt == last).Select(r => r.Id).ToListAsync(ct)).ToList();
        return await db
            .Consumptions.AsNoTracking()
            .Where(c => ids.Contains(c.Id))
            .OrderByDescending(c => c.ConsumedAt)
            .ThenByDescending(c => c.Id)
            .ToListAsync(ct);
    }

    public Task<DateTime?> LastRecordedAsync(Guid participant, Guid format, CancellationToken ct = default) =>
        db
            .Rows.Where(r => r.ParticipantId == participant && r.FormatId == format && r.RoundId == null)
            .MaxAsync(r => (DateTime?)r.RecordedAt, ct);

    public void Add(Consumption consumption) => db.Consumptions.Add(consumption);

    public void Remove(Consumption consumption) => db.Consumptions.Remove(consumption);

    public async Task<IReadOnlyList<ConsumptionFact>> FactsAsync(FactFilter filter, CancellationToken ct = default) =>
        [.. (await Filtered(filter).ToListAsync(ct)).Select(r => r.ToFact())];

    public async Task<IReadOnlyList<Tally>> TallyAsync(FactFilter filter, CancellationToken ct = default) =>
        [
            .. (
                await Filtered(filter)
                    .GroupBy(r => r.ParticipantId)
                    .Select(g => new
                    {
                        g.Key,
                        Points = g.Sum(r => r.Points),
                        Drinks = g.Sum(r => r.Quantity),
                        Nights = g.Select(r => r.Night).Distinct().Count(),
                        LastAt = g.Max(r => r.ConsumedAt),
                    })
                    .ToListAsync(ct)
            ).Select(g => new Tally(g.Key, g.Points, g.Drinks, g.Nights, g.LastAt)),
        ];

    public async Task<IReadOnlyDictionary<Guid, string>> FavoritesAsync(FactFilter filter, CancellationToken ct = default) =>
        (
            await Filtered(filter)
                .GroupBy(r => new { r.ParticipantId, r.DrinkName })
                .Select(g => new
                {
                    g.Key.ParticipantId,
                    g.Key.DrinkName,
                    Count = g.Sum(r => r.Quantity),
                    LastAt = g.Max(r => r.ConsumedAt),
                })
                .ToListAsync(ct)
        )
            .GroupBy(g => g.ParticipantId)
            .ToDictionary(
                g => g.Key,
                g => g.OrderByDescending(d => d.Count).ThenByDescending(d => d.LastAt).ThenBy(d => d.DrinkName).First().DrinkName
            );

    public async Task<IReadOnlyList<LogicalNightDate>> NightsAsync(Guid participant, CancellationToken ct = default) =>
        [
            .. (await db.Rows.Where(r => r.ParticipantId == participant).Select(r => r.Night).Distinct().ToListAsync(ct)).Select(
                n => new LogicalNightDate(n)
            ),
        ];

    public async Task<IReadOnlyList<ConsumptionFact>> CompanyAsync(Guid participant, NightRange range, CancellationToken ct = default)
    {
        var mine = Filtered(new([participant], range));
        return
        [
            .. (
                await Filtered(new(Range: range))
                    .Where(r =>
                        r.ParticipantId != participant
                        && mine.Any(m =>
                            m.Night == r.Night
                            && (
                                m.VenueId != null && m.VenueId == r.VenueId
                                || m.EventId != null && m.EventId == r.EventId
                                || m.RoundId != null && m.RoundId == r.RoundId
                            )
                        )
                    )
                    .ToListAsync(ct)
            ).Select(r => r.ToFact()),
        ];
    }

    private IQueryable<ConsumptionRow> Filtered(FactFilter f)
    {
        var rows = db.Rows;
        if (f.Participants is { } people)
            rows = rows.Where(r => people.Contains(r.ParticipantId));
        if (f.Range is { } range)
        {
            var (from, to) = (range.From, range.To);
            rows = rows.Where(r => r.Night <= to);
            if (from is not null)
                rows = rows.Where(r => r.Night >= from);
        }
        if (f.VenueId is { } venue)
            rows = rows.Where(r => r.VenueId == venue);
        if (f.EventId is { } party)
            rows = rows.Where(r => r.EventId == party);
        if (f.Category is { } category)
            rows = rows.Where(r => r.Category == category);
        return rows;
    }
}
