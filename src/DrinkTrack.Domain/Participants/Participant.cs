using DrinkTrack.Domain.Common;

namespace DrinkTrack.Domain.Participants;

public enum LimitPeriod
{
    Night,
    Week,
}

/// <summary>Aviso que se pone uno mismo. Nunca impide apuntar.</summary>
public sealed record PersonalLimits
{
    public PersonalLimits(decimal? units, decimal? budget, LimitPeriod period)
    {
        if (units is <= 0 or > 100)
            throw new DomainException("El aviso de UBE debe estar entre 0 y 100.");
        if (budget is <= 0 or > 5000)
            throw new DomainException("El presupuesto debe estar entre 0 y 5000 €.");
        if (!Enum.IsDefined(period))
            throw new DomainException("El periodo del aviso no es válido.");
        (Units, Budget, Period) = (units is { } u ? decimal.Round(u, 1) : null, budget is { } b ? decimal.Round(b, 2) : null, period);
    }

    public decimal? Units { get; }
    public decimal? Budget { get; }
    public LimitPeriod Period { get; }
}

public enum LimitLevel
{
    Ok,
    Near,
    Over,
}

public static class PersonalLimitsService
{
    /// <summary>Cerca, desde el 80 %. Null si no se ha puesto ningún aviso.</summary>
    public static LimitLevel? Check(PersonalLimits limits, decimal units, decimal spent)
    {
        if (limits.Units is null && limits.Budget is null)
            return null;
        var used = Math.Max(limits.Units is { } u ? units / u : 0, limits.Budget is { } b ? spent / b : 0);
        return used switch
        {
            >= 1 => LimitLevel.Over,
            >= .8m => LimitLevel.Near,
            _ => LimitLevel.Ok,
        };
    }
}

public sealed record StreakMilestoneReached(Guid ParticipantId, int Weekends) : IDomainEvent;

/// <summary>Lo que esta aplicación sabe de un usuario de CORE: su GUID, el alias con el que aparece ante los demás y sus preferencias.</summary>
public class Participant : AggregateRoot
{
    /// <summary>Solo se anuncian fines de semana seguidos: beber a diario no es algo que celebrar.</summary>
    private static readonly int[] Milestones = [4, 8, 12, 26, 52];

    private Participant() { }

    public Participant(CoreUserId userId, string? name, DateTime nowUtc)
    {
        name = name?.Trim() is { Length: > 0 } n ? n : "Sin nombre";
        (UserId, Alias, CreatedAt) = (userId, name[..Math.Min(name.Length, AliasMax)].Trim(), nowUtc);
    }

    public const int AliasMax = 40;
    public CoreUserId UserId { get; private set; } = null!;
    public string Alias { get; private set; } = "";
    public Guid? DefaultGroupId { get; private set; }
    public PersonalLimits Limits { get; private set; } = new(null, null, LimitPeriod.Night);
    public StreakInfo DailyStreak { get; private set; } = StreakInfo.None;
    public StreakInfo WeekendStreak { get; private set; } = StreakInfo.None;
    public DateTime CreatedAt { get; private set; }

    public void Update(string alias, Guid? defaultGroupId, PersonalLimits limits) =>
        (Alias, DefaultGroupId, Limits) = (Text.Required(alias, AliasMax, "El alias"), defaultGroupId, limits);

    public void ForgetGroup(Guid groupId) => DefaultGroupId = DefaultGroupId == groupId ? null : DefaultGroupId;

    public void UpdateStreaks(StreakInfo daily, StreakInfo weekend)
    {
        // Solo si es la mejor que ha tenido: deshacer y volver a apuntar no la anuncia dos veces.
        if (weekend.Current > WeekendStreak.Best && Milestones.Contains(weekend.Current))
            Raise(new StreakMilestoneReached(Id, weekend.Current));
        (DailyStreak, WeekendStreak) = (daily, weekend);
    }
}
