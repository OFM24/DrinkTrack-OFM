using Artifact.DrinkTrack.MySql.Context;
using DrinkTrack.Domain.Ports;
using Microsoft.EntityFrameworkCore;

namespace Artifact.DrinkTrack.MySql.Repositories;

public class DiscardedPhotoRepository(DrinkTrackDbContext db) : IDiscardedPhotoRepository
{
    public void Add(Guid photo, DateTime dueAt) => db.DiscardedPhotos.Add(new(photo, dueAt));

    public Task RemoveAsync(Guid photo, CancellationToken ct = default) =>
        db.DiscardedPhotos.Where(p => p.PhotoId == photo).ExecuteDeleteAsync(ct);

    public async Task<IReadOnlyList<Guid>> DueAsync(DateTime nowUtc, int max, CancellationToken ct = default) =>
        await db.DiscardedPhotos.Where(p => p.DueAt <= nowUtc).OrderBy(p => p.DueAt).Take(max).Select(p => p.PhotoId).ToListAsync(ct);
}
