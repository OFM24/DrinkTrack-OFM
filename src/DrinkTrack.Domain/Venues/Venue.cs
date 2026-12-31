using DrinkTrack.Domain.Common;

namespace DrinkTrack.Domain.Venues;

public enum VenueType
{
    Bar,
    Pub,
    Pena,
    Home,
    Festival,
    Other,
}

/// <summary>Nombre de un local tal como se compara con los demás.</summary>
public sealed record NormalizedVenueName
{
    public NormalizedVenueName(string name) =>
        Value = Text.Normalize(name) is { Length: > 0 } v ? v : throw new DomainException("El nombre necesita alguna letra o número.");

    public string Value { get; }
}

public sealed record VenueDetails(string Name, VenueType Type, string? Locality = null, GeoCoordinates? Coordinates = null);

public class Venue : AggregateRoot
{
    private Venue() { }

    public Venue(Guid createdBy, VenueDetails details)
    {
        CreatedBy = createdBy;
        Set(details);
    }

    public string Name { get; private set; } = "";
    public VenueType Type { get; private set; }
    public string? Locality { get; private set; }
    public GeoCoordinates? Coordinates { get; private set; }
    public Guid CreatedBy { get; private set; }
    public DateTime? ArchivedAt { get; private set; }

    /// <summary>Dos locales con la misma clave son el mismo. La base de datos no admite repetirla.</summary>
    public string Key { get; private set; } = "";

    /// <summary>Una casa es de quien la apunta: «Casa» de Ana y «Casa» de Luis no son el mismo sitio.</summary>
    public static string KeyOf(Guid createdBy, VenueDetails d) =>
        $"{new NormalizedVenueName(d.Name).Value}|{Text.Normalize(d.Locality ?? "")}{(d.Type == VenueType.Home ? "|" + createdBy : "")}";

    /// <summary>De una casa ajena no se sabe ni cómo se llama, y no se puede abrir.</summary>
    public bool IsPrivateFor(Guid viewer) => Type == VenueType.Home && viewer != CreatedBy;

    public string NameFor(Guid viewer) => IsPrivateFor(viewer) ? "Una casa" : Name;

    public void Edit(Guid by, bool admin, VenueDetails details)
    {
        if (by != CreatedBy && !admin)
            throw new ForbiddenException("Solo puede cambiarlo quien lo creó o un administrador.");
        Set(details);
    }

    public void Archive(bool admin, DateTime nowUtc)
    {
        DemandAdmin(admin);
        ArchivedAt ??= nowUtc;
    }

    public void Restore(bool admin)
    {
        DemandAdmin(admin);
        ArchivedAt = null;
    }

    private void Set(VenueDetails d)
    {
        if (!Enum.IsDefined(d.Type))
            throw new DomainException("El tipo de sitio no es válido.");
        (Name, Type, Locality) = (Text.Required(d.Name, 80, "El nombre"), d.Type, Text.Optional(d.Locality, 60, "La localidad"));
        Coordinates = d.Type == VenueType.Home ? null : d.Coordinates; // Dónde vive alguien no se guarda.
        Key = KeyOf(CreatedBy, d);
    }

    private static void DemandAdmin(bool admin)
    {
        if (!admin)
            throw new ForbiddenException("Solo un administrador puede archivar un local.");
    }
}
