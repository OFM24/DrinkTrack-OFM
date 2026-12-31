using DrinkTrack.Api.Adapters;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace DrinkTrack.Api.Tests;

public class WorkerTests
{
    /// <summary>Una espera agotada llega como una cancelación que nadie ha pedido. Si se escapa del servicio, .NET apaga la aplicación entera.</summary>
    [Fact]
    public async Task Una_espera_agotada_no_apaga_la_aplicacion()
    {
        var scopes = new Unanswered();
        using var worker = new MaintenanceWorker(scopes, TimeProvider.System, NullLogger<MaintenanceWorker>.Instance);
        await worker.StartAsync(CancellationToken.None);
        await scopes.Asked.Task;
        await Task.WhenAny(worker.ExecuteTask!, Task.Delay(200));
        Assert.False(worker.ExecuteTask!.IsCompleted);
        await worker.StopAsync(CancellationToken.None);
        Assert.True(worker.ExecuteTask.IsCompletedSuccessfully);
    }

    private sealed class Unanswered : IServiceScopeFactory
    {
        public TaskCompletionSource Asked { get; } = new();

        public IServiceScope CreateScope()
        {
            Asked.TrySetResult();
            throw new TaskCanceledException("Se ha agotado el tiempo.");
        }
    }
}
