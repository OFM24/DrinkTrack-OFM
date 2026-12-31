using DrinkTrack.Domain.Common;
using DrinkTrack.Domain.Consumptions;
using DrinkTrack.Domain.Events;
using DrinkTrack.Domain.Groups;
using DrinkTrack.Domain.Rounds;
using static DrinkTrack.Tests.Make;

namespace DrinkTrack.Tests;

public class SocialTests
{
    private static (Round Round, IReadOnlyList<Consumption> Consumptions) Invite(
        Guid[] people,
        Guid[]? allowed = null,
        DrinkingEvent? party = null
    )
    {
        var beer = Beer();
        return Round.Invite(
            Ana,
            new(beer, beer.Formats[0].Id, people, (allowed ?? people).ToHashSet(), TotalCost: new(12)),
            new(Now, Bar, party),
            Calendar,
            Now
        );
    }

    [Fact]
    public void Una_ronda_apunta_una_a_cada_uno()
    {
        var party = Party(Luis);
        var (round, consumptions) = Invite([Ana, Luis, Eva, Luis], party: party);
        Assert.Equal([Ana, Luis, Eva], consumptions.Select(c => c.ParticipantId));
        Assert.All(consumptions, c => Assert.Equal((round.Id, Bar, 1), (c.RoundId, c.VenueId, c.Quantity)));
        Assert.Equal([party.Id, party.Id, null], consumptions.Select(c => c.EventId)); // Eva no está en el evento.
        Assert.Equal((party.Id, 12m), (round.EventId, round.TotalCost!.Amount));
        Assert.Equal(consumptions.Select(c => c.Id), round.Recipients.Select(r => r.ConsumptionId));
    }

    [Fact]
    public void Reglas_de_la_ronda()
    {
        Assert.Throws<DomainException>(() => Invite([]));
        Assert.Throws<DomainException>(() => Invite([Ana]));
        Assert.Throws<ForbiddenException>(() => Invite([Luis, Eva], allowed: [Luis]));
        Assert.Throws<DomainException>(() => Invite([.. Enumerable.Range(1, 31).Select(Id)]));
        Assert.Throws<DomainException>(() => Invite([Luis]).Consumptions[0].Correct(Luis, 5, null, new(Now), Calendar, Now));
        var party = Party();
        party.Close(Ana, false, [], Calendar, Now);
        Assert.Throws<DomainException>(() => Invite([Luis], party: party)); // El evento tiene que contar para quien invita.
    }

    [Fact]
    public void A_quien_se_puede_invitar()
    {
        var (group, other, party) = (Crew(Luis, Eva), Crew(Id(4)), Party(Eva, Id(5)));
        Assert.Equal([Ana, Luis, Eva], RoundGuestsService.Of(group, null, party, [group, other]).Order()); // Al elegir grupo, solo a los suyos.
        Assert.Equal([Ana, Eva, Id(5)], RoundGuestsService.Of(null, party, party, [group, other]).Order());
        Assert.Equal([Ana, Eva], RoundGuestsService.Of(group, party, party, []).Order());
        Assert.Equal([Ana, Luis, Eva, Id(4), Id(5)], RoundGuestsService.Of(null, null, party, [group, other]).Order()); // Sin elegir, a toda la gente cercana.
        Assert.Empty(RoundGuestsService.Of(null, null, null, []));
    }

    [Fact]
    public void Sin_elegir_evento_cuenta_para_el_ultimo_en_empezar()
    {
        var party = Party(Luis);
        var newer = new DrinkingEvent(Ana, null, "Cena", Now.AddMinutes(-5), Now.AddHours(1), Now.AddDays(-1));
        Assert.Equal(newer, DrinkingEvent.CountingFor(Ana, Now, [newer, party]));
        Assert.Equal(party, DrinkingEvent.CountingFor(Ana, Now.AddMinutes(-10), [newer, party]));
        Assert.Equal(party, DrinkingEvent.CountingFor(Luis, Now, [newer, party]));
        Assert.Null(DrinkingEvent.CountingFor(Eva, Now, [newer, party]));
    }

    [Fact]
    public void Anularla_se_lleva_todas_sus_consumiciones()
    {
        var (round, consumptions) = Invite([Luis, Eva]);
        Assert.Throws<ForbiddenException>(() => round.Cancel(Luis, consumptions, Now));
        Assert.Throws<DomainException>(() => round.Cancel(Ana, consumptions, Now.AddHours(13)));
        Assert.Throws<DomainException>(() => round.Cancel(Ana, [Consumption()], Now));
        foreach (var c in consumptions)
            c.PullEvents();
        round.Cancel(Ana, consumptions, Now.AddHours(1));
        Assert.All(consumptions, c => Assert.IsType<ConsumptionDeleted>(Assert.Single(c.PullEvents())));
        Assert.Contains(new RoundCancelled(round.Id, Ana), round.PullEvents());
    }

    [Fact]
    public void Quien_no_se_la_tomo_sale_de_la_ronda()
    {
        var (round, consumptions) = Invite([Ana, Luis, Eva]);
        Assert.False(round.Drop(consumptions[1].Id));
        Assert.True(round.Drop(consumptions[2].Id)); // Solo queda quien invitó.
    }

    [Fact]
    public void El_balance_suma_cero_y_dice_a_quien_le_toca()
    {
        RoundFact R(Guid by, int hour, params Guid[] to) => new(Guid.NewGuid(), by, Now.AddHours(hour), to);
        var balance = RoundBalanceService.Balance([R(Ana, 1, Ana, Luis, Eva), R(Ana, 2, Luis, Id(77)), R(Luis, 3, Ana)], [Ana, Luis, Eva]);
        Assert.Equal(
            [(Ana, 2, 3, 1), (Luis, 1, 1, 2), (Eva, 0, 0, 1)],
            balance.OrderBy(b => b.ParticipantId).Select(b => (b.ParticipantId, b.Rounds, b.Given, b.Received))
        );
        Assert.Equal(0, balance.Sum(b => b.Net));
        Assert.Equal(Eva, RoundBalanceService.NextToPay(balance)); // Empata con Luis, pero nunca ha invitado.
        Assert.Null(RoundBalanceService.NextToPay(RoundBalanceService.Balance([], [Ana, Luis])));
        Assert.Null(RoundBalanceService.NextToPay([]));
    }

    [Fact]
    public void Un_grupo_siempre_tiene_quien_lo_lleve()
    {
        var group = new Group(Ana, "Peña", null, Now);
        Assert.Matches("^[A-HJKMNP-Z2-9]{8}$", group.InviteCode);
        Assert.Throws<NotFoundException>(() => group.Join(Luis, "MAL", Now));
        group.Join(Luis, group.InviteCode.ToLowerInvariant().Insert(4, " "), Now.AddDays(1));
        group.Join(Luis, group.InviteCode, Now);
        group.Join(Eva, group.InviteCode, Now.AddDays(2));
        Assert.Equal(3, group.Members.Count);
        Assert.Throws<ForbiddenException>(() => group.Remove(Luis, Eva));
        Assert.Throws<ForbiddenException>(() => group.Edit(Luis, "Otra", null));
        Assert.Throws<DomainException>(() => group.ChangeRole(Ana, Ana, GroupRole.Member));
        Assert.False(group.Remove(Ana, Ana));
        Assert.True(group.IsAdmin(Luis)); // El más antiguo de los que quedan.
        Assert.False(group.Remove(Luis, Eva));
        Assert.True(group.Remove(Luis, Luis));
    }

    [Fact]
    public void Un_evento_solo_cubre_a_los_suyos_y_en_sus_horas()
    {
        var e = new DrinkingEvent(Ana, null, "Fiestas", Now, Now.AddDays(3), Now.AddDays(-1));
        Assert.Equal((EventStatus.Scheduled, EventStatus.Active), (e.StatusAt(Now.AddSeconds(-1)), e.StatusAt(Now)));
        Assert.False(e.Covers(Luis, Now));
        e.Join(Luis, Now);
        e.Join(Luis, Now);
        Assert.Equal(2, e.Participants.Count);
        Assert.True(e.Covers(Luis, Now));
        Assert.False(e.Covers(Luis, Now.AddDays(3)));
        Assert.False(e.Covers(Luis, Now.AddSeconds(-1)));
        Assert.Throws<DomainException>(() => new DrinkingEvent(Ana, null, "X", Now, Now, Now));
        Assert.Throws<DomainException>(() => new DrinkingEvent(Ana, null, "X", Now, Now.AddDays(32), Now));
        Assert.Throws<DomainException>(() => new DrinkingEvent(Ana, null, "X", Now.AddDays(-2), Now.AddDays(-1), Now));
    }

    [Fact]
    public void Al_cerrar_un_evento_se_resume_y_ya_no_cambia()
    {
        var e = new DrinkingEvent(Ana, null, "Fiestas", Now.AddDays(-1), Now.AddDays(3), Now.AddDays(-1));
        ConsumptionFact[] facts =
        [
            Fact(Ana, Now.AddHours(-1), Bar, 3, party: e.Id),
            Fact(Luis, Now, Bar, 6, 2, party: e.Id),
            Fact(Luis, Now, Pub, 4, 1, "Vino", party: e.Id),
            Fact(Eva, Now, Pub, 90),
        ]; // La de Eva es de fuera.
        Assert.Throws<ForbiddenException>(() => e.Close(Luis, false, facts, Calendar, Now));
        Assert.Throws<DomainException>(() => e.Expire(facts, Calendar, Now));
        e.Close(Luis, true, facts, Calendar, Now);
        Assert.Equal(new EventSummary(Luis, 10, 2, 4, 1.32m, 5.2m, "Cerveza", 23, Bar), e.Summary! with { TopVenueId = Bar });
        Assert.Equal([new DrinkingEventClosed(e.Id, null, Luis)], e.PullEvents());
        Assert.Throws<DomainException>(() => e.Close(Ana, false, [], Calendar, Now));
        Assert.Throws<DomainException>(() => e.Join(Eva, Now));
        Assert.False(e.Covers(Ana, Now));
    }

    [Fact]
    public void Un_evento_sin_nada_apuntado_no_tiene_MVP()
    {
        var e = new DrinkingEvent(Ana, null, "Cena", Now, Now.AddHours(2), Now);
        Assert.Throws<DomainException>(() =>
            new DrinkingEvent(Ana, null, "Cena", Now.AddHours(1), Now.AddHours(2), Now).Close(Ana, false, [], Calendar, Now)
        );
        e.Expire([], Calendar, Now.AddHours(2));
        Assert.Equal((null, 0, null, null), (e.Summary!.MvpId, e.Summary.Drinks, e.Summary.StarDrink, e.Summary.PeakHour));
    }
}
