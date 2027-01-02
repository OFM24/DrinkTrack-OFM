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
        services
            .AddScoped<Sessions>()
            .AddScoped<Profiles>()
            .AddScoped<Home>()
            .AddScoped<Feed>()
            .AddScoped<Insights>()
            .AddScoped<Rankings>();
        services.AddScoped<ConsumptionLog>().AddScoped<Photos>().AddScoped<Rounds>().AddScoped<Groups>().AddScoped<Events>();
        services.AddScoped<DrinkCatalog>().AddScoped<VenueDirectory>().AddScoped<Maintenance>();
        services.AddScoped<Access>().AddScoped<OccasionFinder>().AddScoped<Limits>().AddScoped<MayorKeeper>();
        services.AddScoped<ConsumptionViews>().AddScoped<EventViews>().AddScoped<NoticeViews>();

        services.AddScoped<IDomainEventDispatcher, DomainEventDispatcher>();
        services.AddScoped<IDomainEventHandler, UpdateStreaks>();
        services.AddScoped<IDomainEventHandler, UpdateMayors>();
        services.AddScoped<IDomainEventHandler, UpdateLeaders>();
        services.AddScoped<IDomainEventHandler, GrantAchievements>();
        services.AddScoped<IDomainEventHandler, PublishNotices>();
        services.AddScoped<IDomainEventHandler, QueuePhotoDeletions>();
        services.AddScoped<IDomainEventHandler, LogDomainEvents>();
        // El mismo que usan los casos de uso, para que vean lo que ha recibido.
        services.AddScoped<UnlockedAchievements>().AddScoped<IDomainEventHandler>(s => s.GetRequiredService<UnlockedAchievements>());
        return services;
    }
}
