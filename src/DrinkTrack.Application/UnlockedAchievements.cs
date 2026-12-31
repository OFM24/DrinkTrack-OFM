using DrinkTrack.Domain.Achievements;
using DrinkTrack.Domain.Common;
using DrinkTrack.Domain.Ports;

namespace DrinkTrack.Application;

/// <summary>Recuerda los logros que se han dado durante la petición, para contarlos en la respuesta sin volver a buscarlos.</summary>
public class UnlockedAchievements(IAchievementRepository achievements) : IDomainEventHandler
{
    private readonly List<AchievementUnlocked> _unlocked = [];

    public Task HandleAsync(IReadOnlyList<IDomainEvent> events, CancellationToken ct = default)
    {
        _unlocked.AddRange(events.OfType<AchievementUnlocked>());
        return Task.CompletedTask;
    }

    /// <summary>Solo los de esa persona: una bebida también puede dárselos a otra.</summary>
    public async Task<IReadOnlyList<AchievementView>> OfAsync(Guid participant, CancellationToken ct)
    {
        var mine = _unlocked.Where(a => a.ParticipantId == participant).OrderBy(a => a.Code, StringComparer.Ordinal).ToList();
        if (mine.Count == 0)
            return [];
        var catalog = (await achievements.CatalogAsync(ct)).ToDictionary(a => a.Code);
        return [.. mine.Select(a => new AchievementView(a.Code, catalog[a.Code].Name, catalog[a.Code].Description, a.At, 1))];
    }
}
