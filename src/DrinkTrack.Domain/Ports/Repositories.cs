using DrinkTrack.Domain.Achievements;
using DrinkTrack.Domain.Common;
using DrinkTrack.Domain.Consumptions;
using DrinkTrack.Domain.Drinks;
using DrinkTrack.Domain.Events;
using DrinkTrack.Domain.Groups;
using DrinkTrack.Domain.Participants;
using DrinkTrack.Domain.Rankings;
using DrinkTrack.Domain.Rounds;
using DrinkTrack.Domain.Venues;

namespace DrinkTrack.Domain.Ports;

public interface IUnitOfWork
{
    /// <summary>Guarda los cambios y atiende los eventos de dominio en la misma transacción.</summary>
    Task SaveAsync(CancellationToken ct = default);

    /// <summary>
    /// Hace el trabajo entero en una transacción y de uno en uno en toda la aplicación. Lo usan las consumiciones y los miembros de los grupos: el doble
    /// toque, los alcaldes, los líderes o que quede un administrador dependen de lo que otro pueda estar haciendo en ese mismo momento.
    /// </summary>
    Task<T> InTurnAsync<T>(Func<Task<T>> work, CancellationToken ct = default);
}

public interface IDomainEventDispatcher
{
    Task DispatchAsync(IReadOnlyList<IDomainEvent> events, CancellationToken ct = default);
}

public interface IParticipantRepository
{
    Task<Participant?> FindAsync(Guid id, CancellationToken ct = default);
    Task<Participant?> FindAsync(CoreUserId user, CancellationToken ct = default);
    Task<IReadOnlyDictionary<Guid, string>> AliasesAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default);
    Task<IReadOnlyDictionary<Guid, string>> EveryoneAsync(CancellationToken ct = default);
    void Add(Participant participant);
}

public interface IAccessSessionRepository
{
    Task<AccessSession?> FindAsync(string hash, CancellationToken ct = default);
    Task AddAsync(AccessSession session, CancellationToken ct = default);
    Task RemoveAsync(string hash, CancellationToken ct = default);
    Task RemoveFromSsoAsync(string? ssoSession, CoreUserId? user, CancellationToken ct = default);
    Task RemoveExpiredAsync(DateTime nowUtc, CancellationToken ct = default);
}

public interface IGroupRepository
{
    Task<Group?> FindAsync(Guid id, CancellationToken ct = default);
    Task<Group?> FindByCodeAsync(string code, CancellationToken ct = default);
    Task<IReadOnlyList<Group>> OfAsync(Guid participant, CancellationToken ct = default);
    void Add(Group group);
    void Remove(Group group);
}

public interface IDrinkRepository
{
    Task<IReadOnlyList<Drink>> ListAsync(bool includeArchived, CancellationToken ct = default);
    Task<Drink?> FindAsync(Guid id, CancellationToken ct = default);
    Task<Drink?> FindByFormatAsync(Guid formatId, CancellationToken ct = default);
    void Add(Drink drink);
}

public interface IVenueRepository
{
    Task<Venue?> FindAsync(Guid id, CancellationToken ct = default);
    Task<Venue?> FindByKeyAsync(string key, CancellationToken ct = default);

    /// <summary>Los que puede ver una persona: todos menos las casas de los demás.</summary>
    Task<IReadOnlyList<Venue>> ListAsync(Guid viewer, CancellationToken ct = default);
    Task<IReadOnlyDictionary<Guid, Venue>> GetAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default);
    void Add(Venue venue);
}

public interface IMayoraltyRepository
{
    /// <summary>La vigente de un local, para cambiarla.</summary>
    Task<Mayoralty?> CurrentAsync(Guid venue, CancellationToken ct = default);

    /// <summary>Las vigentes de todos los locales, solo para leerlas.</summary>
    Task<IReadOnlyList<Mayoralty>> CurrentAsync(CancellationToken ct = default);
    Task<IReadOnlyList<Mayoralty>> HistoryAsync(Guid venue, int take, CancellationToken ct = default);
    Task<bool> HasBeenMayorAsync(Guid participant, CancellationToken ct = default);
    void Add(Mayoralty mayoralty);
}

public interface IEventRepository
{
    Task<DrinkingEvent?> FindAsync(Guid id, CancellationToken ct = default);

    /// <summary>Los de sus grupos y los abiertos a todos.</summary>
    Task<IReadOnlyList<DrinkingEvent>> VisibleAsync(IReadOnlyCollection<Guid> groups, int take, CancellationToken ct = default);
    Task<IReadOnlyList<DrinkingEvent>> OpenOfAsync(Guid participant, CancellationToken ct = default);
    Task<IReadOnlyList<DrinkingEvent>> ExpiredAsync(DateTime nowUtc, CancellationToken ct = default);
    Task<IReadOnlyDictionary<Guid, DrinkingEvent>> GetAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default);
    void Add(DrinkingEvent drinkingEvent);
}

/// <summary>Qué consumiciones se miran. Lo que queda en null no filtra.</summary>
public sealed record FactFilter(
    IReadOnlyCollection<Guid>? Participants = null,
    NightRange? Range = null,
    Guid? VenueId = null,
    Guid? EventId = null,
    DrinkCategory? Category = null
);

public interface IConsumptionRepository
{
    Task<Consumption?> FindAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<Consumption>> OfRoundAsync(Guid round, CancellationToken ct = default);

    /// <summary>De la más reciente a la más antigua, anteriores a una fecha.</summary>
    Task<IReadOnlyList<Consumption>> LatestAsync(FactFilter filter, DateTime? before, int take, CancellationToken ct = default);
    Task<DateTime?> LastRecordedAsync(Guid participant, Guid format, CancellationToken ct = default);
    void Add(Consumption consumption);
    void Remove(Consumption consumption);

    Task<IReadOnlyList<ConsumptionFact>> FactsAsync(FactFilter filter, CancellationToken ct = default);
    Task<IReadOnlyList<Tally>> TallyAsync(FactFilter filter, CancellationToken ct = default);

    /// <summary>La bebida que más ha tomado cada uno.</summary>
    Task<IReadOnlyDictionary<Guid, string>> FavoritesAsync(FactFilter filter, CancellationToken ct = default);
    Task<IReadOnlyList<LogicalNightDate>> NightsAsync(Guid participant, CancellationToken ct = default);

    /// <summary>Lo que tomaron los demás en las jornadas en las que salió esta persona.</summary>
    Task<IReadOnlyList<ConsumptionFact>> CompanyAsync(Guid participant, NightRange range, CancellationToken ct = default);
}

/// <summary>Fotos por borrar del almacén. Se anotan en la misma transacción que las deja sueltas.</summary>
public interface IDiscardedPhotoRepository
{
    /// <param name="dueAt">Desde cuándo se puede borrar.</param>
    void Add(Guid photo, DateTime dueAt);

    /// <summary>En el acto, dentro de la transacción que haya. Quitar la que no está no es un error.</summary>
    Task RemoveAsync(Guid photo, CancellationToken ct = default);
    Task<IReadOnlyList<Guid>> DueAsync(DateTime nowUtc, int max, CancellationToken ct = default);
}

public class DiscardedPhoto
{
    private DiscardedPhoto() { }

    public DiscardedPhoto(Guid photoId, DateTime dueAt) => (PhotoId, DueAt) = (photoId, dueAt);

    public Guid PhotoId { get; private set; }
    public DateTime DueAt { get; private set; }
}

public interface IRoundRepository
{
    Task<Round?> FindAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyDictionary<Guid, Guid>> InvitersAsync(IReadOnlyCollection<Guid> rounds, CancellationToken ct = default);
    Task<DateTime?> LastRecordedAsync(Guid participant, Guid format, CancellationToken ct = default);
    Task<int> CountAsync(Guid participant, CancellationToken ct = default);
    Task<decimal> PaidAsync(Guid participant, NightRange range, CancellationToken ct = default);

    /// <summary>Las rondas de un grupo, de un evento o, sin ninguno, en las que solo cuentan esas dos personas.</summary>
    Task<IReadOnlyList<RoundFact>> FactsAsync(Guid? group, Guid? @event, (Guid One, Guid Other)? between, CancellationToken ct = default);
    void Add(Round round);
    void Remove(Round round);
}

public interface IAchievementRepository
{
    Task<IReadOnlyList<Achievement>> CatalogAsync(CancellationToken ct = default);
    Task<IReadOnlyList<ParticipantAchievement>> OfAsync(Guid participant, CancellationToken ct = default);
    Task<IReadOnlyDictionary<Guid, int>> EventsWonAsync(IReadOnlyCollection<Guid> participants, CancellationToken ct = default);
    void Add(ParticipantAchievement achievement);
}

public interface INoticeRepository
{
    void Add(Notice notice);

    /// <param name="groups">Grupos cuyos avisos privados se pueden leer.</param>
    Task<IReadOnlyList<Notice>> LatestAsync(
        IReadOnlyCollection<Guid>? participants,
        IReadOnlyCollection<Guid> groups,
        DateTime? after,
        DateTime? before,
        int take,
        CancellationToken ct = default
    );
}

public interface ILeadershipRepository
{
    Task<RankingLeadership?> FindAsync(Guid? group, DateOnly month, CancellationToken ct = default);
    void Add(RankingLeadership leadership);
}
