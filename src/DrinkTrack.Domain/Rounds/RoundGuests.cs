using DrinkTrack.Domain.Events;
using DrinkTrack.Domain.Groups;

namespace DrinkTrack.Domain.Rounds;

public static class RoundGuestsService
{
    /// <summary>
    /// A quién se puede invitar. Eligiendo grupo o evento, a los suyos, y con los dos, a quien esté en ambos. Sin elegir, a quien comparta
    /// algún grupo o el evento en marcha.
    /// </summary>
    /// <param name="chosen">El evento que ha elegido quien invita.</param>
    /// <param name="current">El que está en marcha, lo haya elegido o no.</param>
    /// <param name="own">Los grupos de quien invita. Solo se miran si no elige nada.</param>
    public static IReadOnlySet<Guid> Of(Group? group, DrinkingEvent? chosen, DrinkingEvent? current, IEnumerable<Group> own) =>
        (group, chosen) switch
        {
            (null, null) => own.SelectMany(In).Concat(In(current)).ToHashSet(),
            (null, _) => In(chosen).ToHashSet(),
            (_, null) => In(group).ToHashSet(),
            _ => In(group).Intersect(In(chosen)).ToHashSet(),
        };

    private static IEnumerable<Guid> In(Group group) => group.Members.Select(m => m.ParticipantId);

    private static IEnumerable<Guid> In(DrinkingEvent? party) => party?.Participants.Select(p => p.ParticipantId) ?? [];
}
