using DrinkTrack.Domain.Common;
using DrinkTrack.Domain.Drinks;
using DrinkTrack.Domain.Ports;

namespace DrinkTrack.Application;

public sealed record FormatData(string Name, int VolumeMl, decimal AlcoholPercentage, int? Points = null, decimal? GuidePrice = null)
{
    internal FormatDetails ToDetails() =>
        new(
            Name,
            new VolumeMl(VolumeMl),
            new AlcoholPercentage(AlcoholPercentage),
            Points is { } p ? new Points(p) : null,
            Money.Of(GuidePrice)
        );
}

public sealed record DrinkData(string Name, DrinkCategory Category, IReadOnlyList<FormatData> Formats);

public sealed record DrinkEdit(string Name, DrinkCategory Category);

public sealed record FormatView(
    Guid Id,
    string Name,
    int VolumeMl,
    decimal AlcoholPercentage,
    decimal StandardUnits,
    int Points,
    decimal? GuidePrice,
    bool Archived
);

public sealed record DrinkView(Guid Id, string Name, DrinkCategory Category, bool Archived, IReadOnlyList<FormatView> Formats)
{
    public static DrinkView Of(Drink d, bool includeArchived) =>
        new(
            d.Id,
            d.Name,
            d.Category,
            d.ArchivedAt is not null,
            [
                .. d
                    .Formats.Where(f => includeArchived || f.ArchivedAt is null)
                    .OrderBy(f => f.Position)
                    .Select(f => new FormatView(
                        f.Id,
                        f.Name,
                        f.Volume.Value,
                        f.Alcohol.Value,
                        AlcoholMetricsService.Of(f.Volume, f.Alcohol).StandardUnits,
                        f.Points.Value,
                        f.GuidePrice?.Amount,
                        f.ArchivedAt is not null
                    )),
            ]
        );
}

public class DrinkCatalog(IDrinkRepository drinks, IUnitOfWork unit, TimeProvider clock)
{
    private const string Duplicated = "Ya existe una bebida con ese nombre, quizá archivada.";

    public async Task<IReadOnlyList<DrinkView>> ListAsync(bool includeArchived, CancellationToken ct = default) =>
        [.. (await drinks.ListAsync(includeArchived, ct)).Select(d => DrinkView.Of(d, includeArchived)).Where(d => d.Formats.Count > 0)];

    public async Task<DrinkView> CreateAsync(Me me, DrinkData data, CancellationToken ct = default)
    {
        var drink = new Drink(me.Id, data.Name, data.Category, [.. data.Formats.Select(f => f.ToDetails())], me.IsAdmin);
        drinks.Add(drink);
        await unit.SaveUniqueAsync(Duplicated, ct);
        return DrinkView.Of(drink, true);
    }

    public Task<DrinkView> EditAsync(Me me, Guid id, DrinkEdit data, CancellationToken ct = default) =>
        ChangeAsync(id, d => d.Edit(data.Name, data.Category, me.IsAdmin), ct);

    public Task<DrinkView> AddFormatAsync(Me me, Guid id, FormatData data, CancellationToken ct = default) =>
        ChangeAsync(id, d => d.AddFormat(data.ToDetails(), me.IsAdmin), ct);

    public Task<DrinkView> EditFormatAsync(Me me, Guid id, Guid format, FormatData data, CancellationToken ct = default) =>
        ChangeAsync(id, d => d.EditFormat(format, data.ToDetails(), me.IsAdmin), ct);

    public Task<DrinkView> ArchiveAsync(Me me, Guid id, bool archived, CancellationToken ct = default) =>
        ChangeAsync(
            id,
            d =>
            {
                if (archived)
                    d.Archive(clock.Now(), me.IsAdmin);
                else
                    d.Restore(me.IsAdmin);
            },
            ct
        );

    public Task<DrinkView> ArchiveFormatAsync(Me me, Guid id, Guid format, bool archived, CancellationToken ct = default) =>
        ChangeAsync(
            id,
            d =>
            {
                if (archived)
                    d.ArchiveFormat(format, clock.Now(), me.IsAdmin);
                else
                    d.RestoreFormat(format, me.IsAdmin);
            },
            ct
        );

    private async Task<DrinkView> ChangeAsync(Guid id, Action<Drink> change, CancellationToken ct)
    {
        var drink = await drinks.FindAsync(id, ct) ?? throw new NotFoundException("La bebida no existe.");
        change(drink);
        await unit.SaveUniqueAsync(Duplicated, ct);
        return DrinkView.Of(drink, true);
    }
}
