using DrinkTrack.Domain.Common;

namespace DrinkTrack.Domain.Achievements;

/// <summary>Los códigos que dan las reglas. Los nombres y descripciones están en la base de datos.</summary>
public static class AchievementCodes
{
    public const string First = "estreno",
        Crawler = "ruteros",
        LastStanding = "ultimo-en-pie",
        Sommelier = "sommelier",
        Regular = "fiel-al-local",
        Generous = "generoso",
        Mvp = "mvp-evento",
        IronStreak = "racha-de-hierro",
        Mayor = "alcalde",
        Explorer = "explorador",
        Taster = "catador",
        Centurion = "centurion";
}

/// <summary>Logro del catálogo.</summary>
/// <remarks>Uno repetible se consigue una vez por contexto: el MVP, una vez por evento.</remarks>
public class Achievement
{
    private Achievement() { }

    public Achievement(string code, string name, string description, bool repeatable, int position) =>
        (Code, Name, Description, Repeatable, Position) = (code, name, description, repeatable, position);

    public string Code { get; private set; } = "";
    public string Name { get; private set; } = "";
    public string Description { get; private set; } = "";
    public bool Repeatable { get; private set; }
    public int Position { get; private set; }
}

/// <param name="Context">Vacío si solo se consigue una vez.</param>
public sealed record AchievementKey(string Code, string Context = "");

public sealed record AchievementUnlocked(Guid ParticipantId, string Code, Guid? EventId, DateTime At) : IDomainEvent;

/// <summary>Un logro conseguido. No se retira, aunque después se corrija lo que lo dio.</summary>
public class ParticipantAchievement : AggregateRoot
{
    private ParticipantAchievement() { }

    public ParticipantAchievement(Guid participantId, AchievementKey key, Guid? consumptionId, Guid? eventId, DateTime nowUtc)
    {
        (ParticipantId, Code, Context, ConsumptionId, EventId, UnlockedAt) = (
            participantId,
            key.Code,
            key.Context,
            consumptionId,
            eventId,
            nowUtc.ToSecond()
        );
        Raise(new AchievementUnlocked(ParticipantId, Code, EventId, UnlockedAt));
    }

    public Guid ParticipantId { get; private set; }
    public string Code { get; private set; } = "";
    public string Context { get; private set; } = "";

    /// <summary>Lo que lo disparó. Puede haberse borrado después.</summary>
    public Guid? ConsumptionId { get; private set; }
    public Guid? EventId { get; private set; }
    public DateTime UnlockedAt { get; private set; }

    public AchievementKey Key => new(Code, Context);
}
