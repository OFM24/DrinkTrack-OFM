using DrinkTrack.Application.Ports;
using DrinkTrack.Domain.Common;
using DrinkTrack.Domain.Consumptions;
using DrinkTrack.Domain.Ports;

namespace DrinkTrack.Application;

/// <summary>La foto de lo que se ha tomado cada uno. El archivo está en otra aplicación; aquí, solo cuál es.</summary>
public class Photos(
    IConsumptionRepository consumptions,
    IDiscardedPhotoRepository discarded,
    IPhotoStorage storage,
    ConsumptionViews views,
    IUnitOfWork unit,
    TimeProvider clock
)
{
    public const long MaxBytes = 50 * 1024 * 1024;

    /// <summary>Más de lo que puede tardar una subida.</summary>
    private static readonly TimeSpan Grace = TimeSpan.FromMinutes(30);

    /// <summary>La pone, o cambia la que hubiera.</summary>
    public async Task<ConsumptionView> AddAsync(Me me, Guid id, Stream content, long? length, CancellationToken ct = default)
    {
        if (length is not > 0)
            throw new DomainException("La foto está vacía.");
        if (length > MaxBytes)
            throw new DomainException($"La foto ocupa demasiado: el máximo son {MaxBytes / 1024 / 1024} MB.");
        // Se apunta antes de enviarla como si sobrara. Si algo se corta a mitad, el mantenimiento la borrará: nunca queda una que nadie recuerde.
        var photo = Guid.CreateVersion7();
        await unit.InTurnAsync(
            async () =>
            {
                (await FindAsync(id, ct)).DemandAuthor(me.Id);
                discarded.Add(photo, clock.Now() + Grace);
                await unit.SaveAsync(ct);
            },
            ct
        );
        await storage.StoreAsync(photo, content, length.Value, ct);
        return await ChangeAsync(
            me,
            id,
            async consumption =>
            {
                consumption.AttachPhoto(me.Id, photo);
                await discarded.RemoveAsync(photo, ct);
            },
            ct
        );
    }

    public Task<ConsumptionView> RemoveAsync(Me me, Guid id, CancellationToken ct = default) =>
        ChangeAsync(
            me,
            id,
            consumption =>
            {
                consumption.RemovePhoto(me.Id);
                return Task.CompletedTask;
            },
            ct
        );

    /// <summary>La ve quien puede ver la consumición, que son todos los que usan la aplicación.</summary>
    public async Task<PhotoFile> OpenAsync(Guid id, Guid photo, PhotoSize size, CancellationToken ct = default) =>
        (await FindAsync(id, ct)).PhotoId == photo
            ? await storage.OpenAsync(photo, size, ct)
            : throw new NotFoundException("Esa foto ya no está.");

    private async Task<ConsumptionView> ChangeAsync(Me me, Guid id, Func<Consumption, Task> change, CancellationToken ct)
    {
        var changed = await unit.InTurnAsync(
            async () =>
            {
                var consumption = await FindAsync(id, ct);
                await change(consumption);
                await unit.SaveAsync(ct);
                return consumption;
            },
            ct
        );
        return (await views.OfAsync(me, [changed], ct))[0];
    }

    private async Task<Consumption> FindAsync(Guid id, CancellationToken ct) =>
        await consumptions.FindAsync(id, ct) ?? throw new NotFoundException("Esa consumición ya no existe.");
}

/// <summary>Anota las fotos que sobran, en la misma transacción. Se borran después: el almacén puede no responder ahora.</summary>
public class QueuePhotoDeletions(IDiscardedPhotoRepository discarded, TimeProvider clock) : IDomainEventHandler
{
    public Task HandleAsync(IReadOnlyList<IDomainEvent> events, CancellationToken ct = default)
    {
        foreach (var e in events.OfType<PhotoDiscarded>())
            discarded.Add(e.PhotoId, clock.Now());
        return Task.CompletedTask;
    }
}
