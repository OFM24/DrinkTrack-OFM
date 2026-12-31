using DrinkTrack.Domain.Achievements;
using DrinkTrack.Domain.Common;
using DrinkTrack.Domain.Participants;
using DrinkTrack.Domain.Ports;

namespace DrinkTrack.Application;

public sealed record ProfileData(string Alias, Guid? DefaultGroupId = null, decimal? UnitsLimit = null, decimal? Budget = null, LimitPeriod LimitPeriod = LimitPeriod.Night);
public sealed record PersonView(Guid Id, string Alias);
public sealed record StreaksView(StreakInfo Daily, StreakInfo Weekend);
public sealed record AchievementView(string Code, string Name, string Description, DateTime? UnlockedAt, int Times);
public sealed record ProfileView(Guid Id, ProfileData Data, StreaksView Streaks, IReadOnlyList<AchievementView> Achievements, int Points, int Drinks, int Nights);
/// <param name="Level">Null si no se ha puesto ningún aviso.</param>
public sealed record LimitView(decimal Units, decimal Spent, decimal? UnitsLimit, decimal? Budget, LimitPeriod Period, LimitLevel? Level);

public class Profiles(IParticipantRepository participants, IConsumptionRepository consumptions, IRoundRepository rounds, IAchievementRepository achievements, Access access, IUnitOfWork unit, NightCalendar calendar, TimeProvider clock)
{
    /// <summary>Crea el perfil la primera vez que alguien llega desde el SSO. Su nombre solo sirve de alias inicial: después manda el que elija.</summary>
    public async Task<Guid> EnsureAsync(CoreUserId user, string? name, CancellationToken ct = default)
    {
        if (await participants.FindAsync(user, ct) is { } known) return known.Id;
        var created = new Participant(user, name, clock.Now());
        participants.Add(created);
        try { await unit.SaveAsync(ct); return created.Id; }
        catch (ConflictException) when (!ct.IsCancellationRequested) { return (await participants.FindAsync(user, ct))!.Id; } // Ha entrado a la vez por otra pestaña.
    }

    public async Task<PersonView> WhoAsync(Me me, CancellationToken ct = default) => new(me.Id, (await participants.GetAsync(me.Id, ct)).Alias);

    public async Task<IReadOnlyList<PersonView>> PeopleAsync(CancellationToken ct = default) => [.. (await participants.EveryoneAsync(ct)).Select(p => new PersonView(p.Key, p.Value)).OrderBy(p => p.Alias)];

    public async Task<ProfileView> GetAsync(Me me, CancellationToken ct = default)
    {
        var p = await participants.GetAsync(me.Id, ct);
        var total = (await consumptions.TallyAsync(new([me.Id]), ct)).SingleOrDefault();
        return new(p.Id, new(p.Alias, p.DefaultGroupId, p.Limits.Units, p.Limits.Budget, p.Limits.Period), await StreaksAsync(me.Id, ct), await AchievementsAsync(me.Id, ct), total?.Points ?? 0, total?.Drinks ?? 0, total?.Nights ?? 0);
    }

    // En su turno: si no, a quien sacan de un grupo en ese momento se le quedaría puesto.
    public Task UpdateAsync(Me me, ProfileData data, CancellationToken ct = default) => unit.InTurnAsync(async () =>
    {
        if (data.DefaultGroupId is { } group) await access.GroupAsync(me, group, ct);
        (await participants.GetAsync(me.Id, ct)).Update(data.Alias, data.DefaultGroupId, new(data.UnitsLimit, data.Budget, data.LimitPeriod));
        await unit.SaveAsync(ct);
    }, ct);

    public async Task<LimitView> LimitAsync(Guid participant, CancellationToken ct = default)
    {
        var limits = (await participants.GetAsync(participant, ct)).Limits;
        var range = calendar.RangeOf(limits.Period == LimitPeriod.Week ? TimePeriod.Week : TimePeriod.Tonight, clock.Now());
        var facts = await consumptions.FactsAsync(new([participant], range), ct);
        var (units, spent) = (facts.Sum(f => f.StandardUnits), facts.Sum(f => f.Spent) + await rounds.PaidAsync(participant, range, ct));
        return new(units, spent, limits.Units, limits.Budget, limits.Period, PersonalLimitsService.Check(limits, units, spent));
    }

    /// <summary>Se calculan al leer: la guardada no sabe que hoy ya es otro día.</summary>
    private async Task<StreaksView> StreaksAsync(Guid participant, CancellationToken ct)
    {
        var (nights, today) = (await consumptions.NightsAsync(participant, ct), calendar.NightOf(clock.Now()));
        return new(StreakCalculatorService.Daily(nights, today), StreakCalculatorService.Weekends(nights, today));
    }

    private async Task<IReadOnlyList<AchievementView>> AchievementsAsync(Guid participant, CancellationToken ct)
    {
        var mine = (await achievements.OfAsync(participant, ct)).ToLookup(a => a.Code);
        return [.. (await achievements.CatalogAsync(ct)).Select(a => new AchievementView(a.Code, a.Name, a.Description, mine[a.Code].Select(x => (DateTime?)x.UnlockedAt).Max(), mine[a.Code].Count()))];
    }
}
