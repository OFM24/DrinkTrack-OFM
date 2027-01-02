using DrinkTrack.Domain.Common;
using DrinkTrack.Domain.Ports;
using Microsoft.EntityFrameworkCore;
using MySqlConnector;

namespace Artifact.DrinkTrack.MySql.Context;

public class UnitOfWork(DrinkTrackDbContext db, IDomainEventDispatcher dispatcher) : IUnitOfWork
{
    public async Task SaveAsync(CancellationToken ct = default)
    {
        try
        {
            // Dentro de un turno ya hay transacción, y la confirma él.
            await using var transaction = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(ct) : null;
            while (true)
            {
                // Antes de guardar: una entidad borrada deja de seguirse y se perderían sus eventos.
                var events = db.ChangeTracker.Entries<AggregateRoot>().SelectMany(e => e.Entity.PullEvents()).ToList();
                await db.SaveChangesAsync(ct);
                if (events.Count == 0)
                    break;
                await dispatcher.DispatchAsync(events, ct); // Sus cambios, y sus propios eventos, en la siguiente vuelta.
            }
            if (transaction is not null)
                await transaction.CommitAsync(ct);
        }
        catch (DbUpdateException ex)
            when (ex.InnerException is MySqlException { ErrorCode: MySqlErrorCode.DuplicateKeyEntry or MySqlErrorCode.LockDeadlock })
        {
            db.ChangeTracker.Clear(); // Lo que no se pudo guardar no debe volver a intentarse con el siguiente cambio.
            throw new ConflictException("Ya existe, o se acaba de crear a la vez. Recarga y vuelve a intentarlo.", ex);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            db.ChangeTracker.Clear();
            throw new ConflictException("Se ha hecho otro cambio a la vez. Recarga y vuelve a intentarlo.", ex);
        }
    }

    public async Task<T> InTurnAsync<T>(Func<Task<T>> work, CancellationToken ct = default)
    {
        db.ChangeTracker.Clear(); // Lo leído antes del turno puede haber cambiado.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        // La primera orden: hasta que no le toca no se lee nada, así que lo que lee ya incluye lo que guardó el anterior.
        await db.Database.ExecuteSqlRawAsync("UPDATE `turns` SET `last` = `last` + 1 WHERE `id` = 1", ct);
        try
        {
            var result = await work();
            await transaction.CommitAsync(ct);
            return result;
        }
        catch
        {
            db.ChangeTracker.Clear();
            throw;
        }
    }
}
