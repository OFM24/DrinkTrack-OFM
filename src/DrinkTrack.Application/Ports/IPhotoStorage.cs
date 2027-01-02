namespace DrinkTrack.Application.Ports;

public enum PhotoSize
{
    Thumbnail,
    Preview,
}

/// <summary>Una versión ligera, sin la ubicación ni los demás datos del original.</summary>
public sealed record PhotoFile(Stream Content, string Mime);

/// <summary>Dónde se guardan las fotos. Si no responde, lanza <see cref="Domain.Common.UnavailableException"/>.</summary>
public interface IPhotoStorage
{
    /// <summary>False si no se ha configurado ninguno: entonces no se ofrece añadir fotos.</summary>
    bool IsAvailable { get; }

    /// <summary>La rechaza con una <see cref="Domain.Common.DomainException"/> si no es una foto o no cabe.</summary>
    Task StoreAsync(Guid photo, Stream content, long length, CancellationToken ct = default);
    Task<PhotoFile> OpenAsync(Guid photo, PhotoSize size, CancellationToken ct = default);

    /// <summary>Borrar la que no existe no es un error.</summary>
    Task DeleteAsync(Guid photo, CancellationToken ct = default);
}
