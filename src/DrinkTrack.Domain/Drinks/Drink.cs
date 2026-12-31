using DrinkTrack.Domain.Common;

namespace DrinkTrack.Domain.Drinks;

public enum DrinkCategory
{
    Beer,
    Wine,
    Vermouth,
    Cider,
    Mixed,
    Shot,
    Liqueur,
}

/// <param name="Points">Null: los que salen del alcohol que lleva. Solo un administrador los pone a mano.</param>
public sealed record FormatDetails(
    string Name,
    VolumeMl Volume,
    AlcoholPercentage Alcohol,
    Points? Points = null,
    Money? GuidePrice = null
);

public class DrinkFormat
{
    private DrinkFormat() { }

    internal DrinkFormat(FormatDetails details, int position)
    {
        Position = position;
        Change(details);
    }

    public Guid Id { get; private set; } = Guid.CreateVersion7();
    public string Name { get; private set; } = "";
    public VolumeMl Volume { get; private set; } = null!;
    public AlcoholPercentage Alcohol { get; private set; } = null!;
    public Points Points { get; private set; } = null!;
    public Money? GuidePrice { get; private set; }
    public int Position { get; private set; }
    public DateTime? ArchivedAt { get; private set; }

    internal void Change(FormatDetails d) =>
        (Name, Volume, Alcohol, Points, GuidePrice) = (
            Text.Required(d.Name, 40, "El formato"),
            d.Volume,
            d.Alcohol,
            d.Points ?? Points.Suggested(AlcoholMetricsService.Of(d.Volume, d.Alcohol)),
            d.GuidePrice
        );

    internal void Archive(DateTime? at) => ArchivedAt = at;
}

/// <summary>Bebida del catálogo, con los formatos en los que se pide. No se borra: lo ya apuntado la sigue nombrando.</summary>
public class Drink : AggregateRoot
{
    private readonly List<DrinkFormat> _formats = [];

    private Drink() { }

    public Drink(Guid createdBy, string name, DrinkCategory category, IReadOnlyCollection<FormatDetails> formats, bool admin)
    {
        CreatedBy = createdBy;
        Classify(name, category);
        if (formats.Count == 0)
            throw new DomainException("Una bebida necesita al menos un formato.");
        foreach (var format in formats)
            AddFormat(format, admin);
    }

    public string Name { get; private set; } = "";
    public string NormalizedName { get; private set; } = "";
    public DrinkCategory Category { get; private set; }

    /// <summary>Null: viene de serie.</summary>
    public Guid? CreatedBy { get; private set; }
    public int Position { get; private set; } = 1000;
    public DateTime? ArchivedAt { get; private set; }
    public IReadOnlyList<DrinkFormat> Formats => _formats;

    public void Edit(string name, DrinkCategory category, bool admin)
    {
        DemandAdmin(admin);
        Classify(name, category);
    }

    public DrinkFormat AddFormat(FormatDetails details, bool admin)
    {
        if (details.Points is not null)
            DemandAdmin(admin, "Los puntos solo los cambia un administrador: se calculan a partir del alcohol.");
        if (_formats.Count >= 20)
            throw new DomainException("Una bebida admite hasta 20 formatos.");
        DemandFree(details.Name, null);
        var format = new DrinkFormat(details, _formats.Count + 1);
        _formats.Add(format);
        return format;
    }

    /// <summary>Lo ya apuntado no cambia: cada consumición guarda los datos que tenía el formato en su momento.</summary>
    public void EditFormat(Guid id, FormatDetails details, bool admin)
    {
        DemandAdmin(admin);
        DemandFree(details.Name, id);
        Format(id).Change(details);
    }

    public void Archive(DateTime nowUtc, bool admin)
    {
        DemandAdmin(admin);
        ArchivedAt ??= nowUtc;
    }

    public void Restore(bool admin)
    {
        DemandAdmin(admin);
        ArchivedAt = null;
    }

    public void ArchiveFormat(Guid id, DateTime nowUtc, bool admin)
    {
        DemandAdmin(admin);
        Format(id).Archive(nowUtc);
    }

    public void RestoreFormat(Guid id, bool admin)
    {
        DemandAdmin(admin);
        Format(id).Archive(null);
    }

    public DrinkFormat Format(Guid id) =>
        _formats.SingleOrDefault(f => f.Id == id) ?? throw new NotFoundException("Ese formato no existe.");

    public DrinkFormat Available(Guid formatId)
    {
        var format = Format(formatId);
        return ArchivedAt is null && format.ArchivedAt is null
            ? format
            : throw new DomainException($"«{Name}, {format.Name}» ya no está en el catálogo. Elige otra.");
    }

    private void Classify(string name, DrinkCategory category)
    {
        if (!Enum.IsDefined(category))
            throw new DomainException("La categoría no es válida.");
        name = Text.Required(name, 60, "El nombre");
        (Name, NormalizedName, Category) = (name, Text.Normalize(name), category);
        if (NormalizedName.Length == 0)
            throw new DomainException("El nombre necesita alguna letra o número.");
    }

    private void DemandFree(string name, Guid? except)
    {
        if (_formats.Any(f => f.Id != except && Text.Normalize(f.Name) == Text.Normalize(name)))
            throw new ConflictException($"«{Name}» ya tiene el formato «{name.Trim()}».");
    }

    private static void DemandAdmin(bool admin, string why = "El catálogo solo lo cambia un administrador.")
    {
        if (!admin)
            throw new ForbiddenException(why);
    }
}
