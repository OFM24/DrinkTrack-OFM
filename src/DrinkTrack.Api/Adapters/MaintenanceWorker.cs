using DrinkTrack.Application;

namespace DrinkTrack.Api.Adapters;

/// <summary>Cierra los eventos al terminar y borra las fotos que sobran. Cada hora revisa los alcaldes: sus puntos caducan aunque nadie apunte nada.</summary>
public class MaintenanceWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<MaintenanceWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stopping)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1), clock);
        for (var minute = 0; !stopping.IsCancellationRequested; minute++)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var maintenance = scope.ServiceProvider.GetRequiredService<Maintenance>();
                await maintenance.CloseExpiredEventsAsync(stopping);
                if (minute % 60 == 0)
                    await maintenance.RefreshMayorsAsync(stopping);
                await maintenance.DeletePhotosAsync(stopping); // Lo último: depende de otra aplicación, que puede no responder.
            }
            // También una cancelación que nadie ha pedido, como una espera agotada: si saliera de aquí, .NET apagaría la aplicación.
            catch (Exception ex) when (ex is not OperationCanceledException || !stopping.IsCancellationRequested)
            {
                log.LogWarning(ex, "Ha fallado el mantenimiento. Se repite en un minuto.");
            }
            try
            {
                if (!await timer.WaitForNextTickAsync(stopping))
                    return;
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }
}
