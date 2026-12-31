using DrinkTrack.Domain.Common;
using DrinkTrack.Domain.Consumptions;
using DrinkTrack.Domain.Drinks;
using DrinkTrack.Domain.Events;
using DrinkTrack.Domain.Ports;
using DrinkTrack.Domain.Rounds;

namespace DrinkTrack.Application;

/// <param name="At">Null: ahora.</param>
/// <param name="EventId">Null: el evento activo en el que esté apuntado, si hay alguno.</param>
/// <param name="WithoutEvent">Que no cuente para ningún evento.</param>
/// <param name="Confirmed">Ha dicho que no es un doble toque.</param>
public sealed record ConsumptionData(Guid FormatId, int Quantity = 1, DateTime? At = null, Guid? VenueId = null, decimal? Price = null, Guid? EventId = null, bool WithoutEvent = false, bool Confirmed = false);
public sealed record CorrectionData(int Quantity, DateTime At, Guid? VenueId = null, decimal? Price = null);
public sealed record RoundData(Guid FormatId, IReadOnlyList<Guid> People, Guid? GroupId = null, Guid? VenueId = null, Guid? EventId = null, decimal? TotalCost = null, bool Confirmed = false);

public sealed record ReactionView(ReactionType Type, int Count, bool Mine);
/// <param name="IsVenuePrivate">Es la casa de otra persona: no se puede abrir.</param>
public sealed record ConsumptionView(Guid Id, PersonView Person, bool IsMine, Guid FormatId, string DrinkName, string FormatName, DrinkCategory Category, int Quantity, int Points, decimal StandardUnits, decimal? Price,
    DateTime ConsumedAt, Guid? VenueId, string? VenueName, bool IsVenuePrivate, string? EventName, Guid? RoundId, PersonView? InvitedBy, IReadOnlyList<ReactionView> Reactions);
public sealed record RecordResult(ConsumptionView Consumption, IReadOnlyList<AchievementView> Unlocked, LimitView Limit);
public sealed record RoundResult(Guid Id, IReadOnlyList<ConsumptionView> Consumptions, IReadOnlyList<AchievementView> Unlocked);

/// <summary>Completa las consumiciones con los nombres que puede ver quien pregunta.</summary>
public class ConsumptionViews(IParticipantRepository participants, IVenueRepository venues, IEventRepository events, IGroupRepository groups, IRoundRepository rounds)
{
    public async Task<IReadOnlyList<ConsumptionView>> OfAsync(Me me, IReadOnlyList<Consumption> list, CancellationToken ct = default)
    {
        if (list.Count == 0) return [];
        var inviters = await rounds.InvitersAsync(Ids(c => c.RoundId), ct);
        var aliases = await participants.AliasesAsync([.. list.Select(c => c.ParticipantId).Concat(inviters.Values).Distinct()], ct);
        var places = await venues.GetAsync(Ids(c => c.VenueId), ct);
        var parties = await events.GetAsync(Ids(c => c.EventId), ct);
        var mine = parties.Values.Any(e => e.GroupId is not null) ? (await groups.OfAsync(me.Id, ct)).Select(g => (Guid?)g.Id).ToHashSet() : [];
        return [.. list.Select(View)];

        ConsumptionView View(Consumption c)
        {
            var isMine = c.ParticipantId == me.Id;
            var place = c.VenueId is { } v ? places.GetValueOrDefault(v) : null;
            var party = c.EventId is { } e ? parties.GetValueOrDefault(e) : null;
            if (party?.GroupId is { } group && !mine.Contains(group)) party = null;
            return new(c.Id, new(c.ParticipantId, aliases.Alias(c.ParticipantId)), isMine,
                c.FormatId, c.DrinkName, c.FormatName, c.Category, c.Quantity, c.PointsAwarded, c.StandardUnits,
                isMine ? c.UnitPrice?.Amount : null, // Lo que gasta cada uno es cosa suya.
                c.ConsumedAt, c.VenueId, place?.NameFor(me.Id), place?.IsPrivateFor(me.Id) == true, party?.Name,
                c.RoundId, c.RoundId is { } r && inviters.TryGetValue(r, out var by) ? new(by, aliases.Alias(by)) : null, Reactions(c));
        }

        IReadOnlyList<ReactionView> Reactions(Consumption c) =>
            [.. c.Reactions.GroupBy(x => x.Type).OrderBy(g => g.Key).Select(g => new ReactionView(g.Key, g.Count(), g.Any(x => x.ParticipantId == me.Id)))];

        IReadOnlyCollection<Guid> Ids(Func<Consumption, Guid?> id) => [.. list.Select(id).OfType<Guid>().Distinct()];
    }
}

public class ConsumptionLog(IConsumptionRepository consumptions, IDrinkRepository drinks, IVenueRepository venues, IEventRepository events, IRoundRepository rounds, IGroupRepository groups, IAchievementRepository achievements,
    Access access, Profiles profiles, ConsumptionViews views, IUnitOfWork unit, NightCalendar calendar, TimeProvider clock)
{
    public Task<RecordResult> RecordAsync(Me me, ConsumptionData data, CancellationToken ct = default) => unit.InTurnAsync(async () =>
    {
        var now = clock.Now();
        DoubleTapGuard.Check(await consumptions.LastRecordedAsync(me.Id, data.FormatId, ct), now, data.Confirmed);
        var (drink, at) = (await DrinkAsync(data.FormatId, ct), data.At ?? now);
        var venue = await venues.UsableAsync(data.VenueId, ct);
        var party = data.WithoutEvent ? null : await EventAsync(me, data.EventId, at, ct);
        var consumption = new Consumption(me.Id, drink, data.FormatId, data.Quantity, Money.Of(data.Price), new(at, venue?.Id, party?.Id), calendar, now);
        consumptions.Add(consumption);
        var owned = await OwnedAsync(me, ct);
        await unit.SaveAsync(ct);
        return new RecordResult((await views.OfAsync(me, [consumption], ct))[0], await UnlockedAsync(me, owned, ct), await profiles.LimitAsync(me.Id, ct));
    }, ct);

    /// <summary>«¡Yo también!»: la misma bebida, el mismo formato y el mismo local, ahora.</summary>
    public async Task<RecordResult> MeTooAsync(Me me, Guid id, bool confirmed, CancellationToken ct = default)
    {
        var other = await FindAsync(id, ct);
        var venue = other.VenueId is { } v && await venues.FindAsync(v, ct) is { ArchivedAt: null } ? other.VenueId : null;
        return await RecordAsync(me, new(other.FormatId, VenueId: venue, Confirmed: confirmed), ct);
    }

    public Task<ConsumptionView> CorrectAsync(Me me, Guid id, CorrectionData data, CancellationToken ct = default) => unit.InTurnAsync(async () =>
    {
        var consumption = await FindAsync(id, ct);
        var venue = data.VenueId == consumption.VenueId ? data.VenueId : (await venues.UsableAsync(data.VenueId, ct))?.Id;
        // Sigue en su evento mientras la hora caiga dentro. Uno ya cerrado no cambia.
        var party = consumption.EventId is { } e && await events.FindAsync(e, ct) is { } current && (current.ClosedAt is not null || current.Covers(me.Id, data.At)) ? current : null;
        consumption.Correct(me.Id, data.Quantity, Money.Of(data.Price), data.At, venue, party?.Id, calendar, clock.Now());
        await unit.SaveAsync(ct);
        return (await views.OfAsync(me, [consumption], ct))[0];
    }, ct);

    public Task DeleteAsync(Me me, Guid id, CancellationToken ct = default) => unit.InTurnAsync(async () =>
    {
        var consumption = await FindAsync(id, ct);
        consumption.Delete(me.Id);
        if (consumption.RoundId is { } r && await rounds.FindAsync(r, ct) is { } round && round.Drop(id)) rounds.Remove(round);
        consumptions.Remove(consumption);
        await unit.SaveAsync(ct);
        return true;
    }, ct);

    public async Task<ConsumptionView> ReactAsync(Me me, Guid id, ReactionType? type, CancellationToken ct = default)
    {
        var consumption = await FindAsync(id, ct);
        consumption.React(me.Id, type);
        await unit.SaveAsync(ct);
        return (await views.OfAsync(me, [consumption], ct))[0];
    }

    public Task<RoundResult> InviteAsync(Me me, RoundData data, CancellationToken ct = default) => unit.InTurnAsync(async () =>
    {
        var now = clock.Now();
        DoubleTapGuard.Check(await rounds.LastRecordedAsync(me.Id, data.FormatId, ct), now, data.Confirmed);
        var drink = await DrinkAsync(data.FormatId, ct);
        var venue = await venues.UsableAsync(data.VenueId, ct);
        var scope = await access.ScopeAsync(me, data.GroupId, data.EventId, ct);
        var party = await EventAsync(me, data.EventId, now, ct);
        var enrolled = party?.Participants.Select(p => p.ParticipantId).ToHashSet() ?? [];
        var allowed = (scope.Participants ?? (scope.Event is not null ? enrolled : [.. (await groups.OfAsync(me.Id, ct)).SelectMany(g => g.Members).Select(m => m.ParticipantId), .. enrolled])).ToHashSet();
        if (scope.Event is not null) allowed.IntersectWith(enrolled);
        var (round, created) = Round.Invite(me.Id, data.People, allowed, drink, data.FormatId, data.GroupId, new(now, venue?.Id, party?.Id), enrolled, Money.Of(data.TotalCost), calendar, now);
        rounds.Add(round);
        foreach (var consumption in created) consumptions.Add(consumption);
        var owned = await OwnedAsync(me, ct);
        await unit.SaveAsync(ct);
        return new RoundResult(round.Id, await views.OfAsync(me, created, ct), await UnlockedAsync(me, owned, ct));
    }, ct);

    public Task CancelRoundAsync(Me me, Guid id, CancellationToken ct = default) => unit.InTurnAsync(async () =>
    {
        var round = await rounds.FindAsync(id, ct) ?? throw new NotFoundException("La ronda no existe.");
        var served = await consumptions.OfRoundAsync(id, ct);
        round.Cancel(me.Id, served, clock.Now());
        foreach (var consumption in served) consumptions.Remove(consumption);
        rounds.Remove(round);
        await unit.SaveAsync(ct);
        return true;
    }, ct);

    private async Task<Consumption> FindAsync(Guid id, CancellationToken ct) => await consumptions.FindAsync(id, ct) ?? throw new NotFoundException("Esa consumición ya no existe.");
    private async Task<Drink> DrinkAsync(Guid format, CancellationToken ct) => await drinks.FindByFormatAsync(format, ct) ?? throw new NotFoundException("Ese formato no existe.");

    private async Task<DrinkingEvent?> EventAsync(Me me, Guid? id, DateTime at, CancellationToken ct)
    {
        if (id is not { } chosen) return (await events.OpenOfAsync(me.Id, ct)).Where(e => e.Covers(me.Id, at)).MaxBy(e => (e.StartsAt, e.Id));
        var found = await access.EventAsync(me, chosen, ct);
        return found.Covers(me.Id, at) ? found : throw new DomainException($"«{found.Name}» no está en marcha a esa hora, o no estás apuntado.");
    }

    private async Task<IReadOnlySet<Guid>> OwnedAsync(Me me, CancellationToken ct) => (await achievements.OfAsync(me.Id, ct)).Select(a => a.Id).ToHashSet();

    /// <summary>Los que no tenía antes de guardar.</summary>
    private async Task<IReadOnlyList<AchievementView>> UnlockedAsync(Me me, IReadOnlySet<Guid> owned, CancellationToken ct)
    {
        var fresh = (await achievements.OfAsync(me.Id, ct)).Where(a => !owned.Contains(a.Id)).ToList();
        if (fresh.Count == 0) return [];
        var catalog = (await achievements.CatalogAsync(ct)).ToDictionary(a => a.Code);
        return [.. fresh.Select(a => new AchievementView(a.Code, catalog[a.Code].Name, catalog[a.Code].Description, a.UnlockedAt, 1))];
    }
}
