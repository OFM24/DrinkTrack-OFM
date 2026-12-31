using DrinkTrack.Domain.Ports;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DrinkTrack.Application;

public static class ServiceExtensions
{
    /// <summary>Registra los casos de uso. Quien llama aporta los adaptadores de los puertos y el calendario de jornadas.</summary>
    public static IServiceCollection AddDrinkTrackApplication(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<Access>().AddScoped<Sessions>().AddScoped<Profiles>().AddScoped<DrinkCatalog>().AddScoped<VenueDirectory>().AddScoped<Rankings>().AddScoped<Groups>().AddScoped<Events>()
            .AddScoped<ConsumptionViews>().AddScoped<ConsumptionLog>().AddScoped<Feed>().AddScoped<Insights>().AddScoped<MayorKeeper>().AddScoped<Maintenance>();
        return services.AddScoped<IDomainEventDispatcher, DomainEventDispatcher>()
            .AddScoped<IDomainEventHandler, UpdateStreaks>().AddScoped<IDomainEventHandler, UpdateMayors>().AddScoped<IDomainEventHandler, UpdateLeaders>()
            .AddScoped<IDomainEventHandler, GrantAchievements>().AddScoped<IDomainEventHandler, PublishNotices>().AddScoped<IDomainEventHandler, LogDomainEvents>();
    }
}
