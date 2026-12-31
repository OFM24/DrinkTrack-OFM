using DrinkTrack.Domain.Common;
using DrinkTrack.Domain.Events;
using DrinkTrack.Domain.Groups;
using DrinkTrack.Domain.Participants;
using DrinkTrack.Domain.Ports;
using DrinkTrack.Domain.Rounds;

namespace DrinkTrack.Application;

/// <summary>Quien hace la petición.</summary>
public sealed record Me(Guid Id, bool IsAdmin);

/// <summary>A quién y qué se mira: todos, un grupo o un evento.</summary>
public sealed record Scope(Group? Group, DrinkingEvent? Event)
{
    public IReadOnlyCollection<Guid>? Participants => Group is null ? null : [.. Group.Members.Select(m => m.ParticipantId)];
}

/// <summary>Lo privado de un grupo no existe para quien no es miembro.</summary>
public class Access(IGroupRepository groups, IEventRepository events)
{
    public async Task<Group> GroupAsync(Me me, Guid id, CancellationToken ct = default) =>
        await groups.FindAsync(id, ct) is { } g && g.Has(me.Id) ? g : throw new NotFoundException("El grupo no existe.");

    public async Task<DrinkingEvent> EventAsync(Me me, Guid id, CancellationToken ct = default)
    {
        var e = await events.FindAsync(id, ct) ?? throw new NotFoundException("El evento no existe.");
        return e.GroupId is not { } group || await groups.FindAsync(group, ct) is { } g && g.Has(me.Id)
            ? e
            : throw new NotFoundException("El evento no existe.");
    }

    public async Task<Scope> ScopeAsync(Me me, Guid? group, Guid? @event, CancellationToken ct = default) =>
        new(group is { } g ? await GroupAsync(me, g, ct) : null, @event is { } e ? await EventAsync(me, e, ct) : null);

    /// <param name="current">El evento en marcha para quien invita, lo haya elegido o no.</param>
    public async Task<IReadOnlySet<Guid>> GuestsAsync(Me me, Scope scope, DrinkingEvent? current, CancellationToken ct = default) =>
        RoundGuestsService.Of(
            scope.Group,
            scope.Event,
            current,
            scope is { Group: null, Event: null } ? await groups.OfAsync(me.Id, ct) : []
        );
}

internal static class SharedExtensions
{
    public static DateTime Now(this TimeProvider clock) => clock.GetUtcNow().UtcDateTime;

    public static async Task<Participant> GetAsync(this IParticipantRepository participants, Guid id, CancellationToken ct) =>
        await participants.FindAsync(id, ct) ?? throw new NotFoundException("Tu perfil no existe. Vuelve a entrar.");

    public static string Alias(this IReadOnlyDictionary<Guid, string> aliases, Guid id) => aliases.GetValueOrDefault(id, "Alguien");

    /// <summary>Un turno del que no hace falta devolver nada.</summary>
    public static Task InTurnAsync(this IUnitOfWork unit, Func<Task> work, CancellationToken ct) =>
        unit.InTurnAsync(
            async () =>
            {
                await work();
                return true;
            },
            ct
        );

    /// <summary>Con los nombres repetidos la base de datos responde un conflicto genérico: aquí se dice cuál es.</summary>
    public static async Task SaveUniqueAsync(this IUnitOfWork unit, string duplicated, CancellationToken ct)
    {
        try
        {
            await unit.SaveAsync(ct);
        }
        catch (ConflictException ex)
        {
            throw new ConflictException(duplicated, ex);
        }
    }
}
