using DrinkTrack.Domain.Common;
using DrinkTrack.Domain.Consumptions;
using DrinkTrack.Domain.Drinks;
using DrinkTrack.Domain.Venues;
using static DrinkTrack.Tests.Make;

namespace DrinkTrack.Tests;

public class ConsumptionTests
{
    [Fact]
    public void Cambiar_el_catalogo_no_toca_lo_ya_apuntado()
    {
        var beer = Beer();
        var c = Consumption(quantity: 2, drink: beer);
        beer.EditFormat(beer.Formats[0].Id, new("Tercio grande", new(500), new(8), new(50)), admin: true);
        beer.Edit("Otra", DrinkCategory.Wine, admin: true);
        beer.Archive(Now, admin: true);
        Assert.Equal(
            ("Cerveza", "Tercio", DrinkCategory.Beer, 6, 330, 26.04m, 2.6m),
            (c.DrinkName, c.FormatName, c.Category, c.PointsAwarded, c.Volume.Value, c.AlcoholGrams, c.StandardUnits)
        );
        c.Correct(Ana, 3, null, new(Now), Calendar, Now); // Corregir la cantidad usa los puntos de entonces.
        Assert.Equal(9, c.PointsAwarded);
        Assert.Throws<DomainException>(() => Consumption(drink: beer)); // Archivada: no se puede volver a pedir.
    }

    [Fact]
    public void La_jornada_y_los_limites_de_fecha_y_cantidad()
    {
        Assert.Equal(Night(2026, 12, 11), Consumption(at: Utc(2026, 12, 12, 1, 30)).Night);
        Assert.Equal(Now, Consumption(at: Now.AddSeconds(90)).ConsumedAt); // El reloj del móvil algo adelantado.
        Assert.Throws<DomainException>(() => Consumption(at: Now.AddMinutes(3)));
        Assert.Throws<DomainException>(() => Consumption(at: Now.AddDays(-366)));
        Assert.Throws<DomainException>(() => Consumption(quantity: 0));
        Assert.Throws<DomainException>(() => Consumption(quantity: 11));
    }

    [Fact]
    public void Solo_la_cambia_quien_la_tomo()
    {
        var c = Consumption(venue: Bar);
        c.PullEvents();
        Assert.Throws<ForbiddenException>(() => c.Correct(Luis, 1, null, new(Now), Calendar, Now));
        Assert.Throws<ForbiddenException>(() => c.Delete(Luis));
        Assert.Empty(c.PullEvents());
        c.Correct(Ana, 1, new(2.5m), new(Now.AddDays(-1), Pub), Calendar, Now);
        c.Delete(Ana);
        Assert.Equal(
            [
                new ConsumptionCorrected(c.Id, Ana, Bar, Pub, Night(2026, 12, 12), Night(2026, 12, 11)),
                new ConsumptionDeleted(c.Id, Ana, Pub, Night(2026, 12, 11)),
            ],
            c.PullEvents()
        );
    }

    [Fact]
    public void Solo_cuenta_para_un_evento_en_marcha_en_el_que_este()
    {
        var party = Party(Luis);
        Assert.Equal(party.Id, Consumption(Luis, party: party).EventId);
        Assert.Throws<DomainException>(() => Consumption(Eva, party: party));
        Assert.Throws<DomainException>(() => Consumption(Luis, at: Now.AddHours(-2), party: party));
        party.Close(Ana, false, [], Calendar, Now);
        Assert.Throws<DomainException>(() => Consumption(Luis, party: party));
    }

    [Fact]
    public void Al_corregir_la_hora_sigue_en_su_evento_mientras_caiga_dentro()
    {
        var party = Party();
        var c = Consumption(party: party);
        c.Correct(Ana, 2, null, new(Now.AddMinutes(-30), Bar, party), Calendar, Now);
        Assert.Equal(party.Id, c.EventId);
        Assert.Throws<DomainException>(() => c.Correct(Ana, 1, null, new(Now, null, Party()), Calendar, Now)); // A otro no se cambia.
        Assert.Throws<DomainException>(() => c.Correct(Ana, 1, null, new(Now), Calendar, Now)); // Ni se saca sin mirarlo.
        c.Correct(Ana, 2, null, new(Now.AddHours(-2), Bar, party), Calendar, Now);
        Assert.Null(c.EventId);
        Assert.Throws<DomainException>(() => c.Correct(Ana, 1, null, new(Now, null, party), Calendar, Now)); // Y no se vuelve.
    }

    [Fact]
    public void De_un_evento_cerrado_no_sale_aunque_cambie_la_hora()
    {
        var party = Party();
        var c = Consumption(party: party);
        party.Close(Ana, false, [], Calendar, Now);
        c.Correct(Ana, 1, null, new(Now.AddDays(-3), null, party), Calendar, Now);
        Assert.Equal(party.Id, c.EventId);
    }

    [Fact]
    public void Una_reaccion_por_persona()
    {
        var c = Consumption();
        c.React(Luis, ReactionType.Fire);
        c.React(Eva, ReactionType.Fire);
        c.React(Luis, ReactionType.Clap);
        Assert.Equal([(Luis, ReactionType.Clap), (Eva, ReactionType.Fire)], c.Reactions.Select(r => (r.ParticipantId, r.Type)));
        c.React(Luis, null);
        c.React(Luis, null);
        Assert.Equal(Eva, Assert.Single(c.Reactions).ParticipantId);
    }

    [Fact]
    public void El_doble_toque_pide_confirmacion()
    {
        DoubleTapGuard.Check(null, Now, false);
        Assert.Throws<DoubleTapException>(() => DoubleTapGuard.Check(Now.AddSeconds(-14), Now, false));
        DoubleTapGuard.Check(Now.AddSeconds(-14), Now, true);
        DoubleTapGuard.Check(Now.AddSeconds(-15), Now, false);
    }

    [Fact]
    public void Solo_un_administrador_decide_los_puntos_y_archiva()
    {
        FormatDetails Barrel(int? points = null) => new("Barril", new(5000), new(5), points is { } p ? new(p) : null);
        Assert.Throws<ForbiddenException>(() => new Drink(Ana, "Trampa", DrinkCategory.Beer, [Barrel(100)], admin: false));
        Assert.Equal(10, new Drink(Ana, "Trampa", DrinkCategory.Beer, [Barrel()], admin: false).Formats[0].Points.Value);
        Assert.Equal(40, new Drink(Ana, "Premio", DrinkCategory.Beer, [Barrel(40)], admin: true).Formats[0].Points.Value);
        var beer = Beer();
        Assert.Throws<ForbiddenException>(() => beer.EditFormat(beer.Formats[0].Id, Barrel(), admin: false));
        Assert.Throws<ForbiddenException>(() => beer.Archive(Now, admin: false));
        Assert.Throws<ConflictException>(() => beer.AddFormat(new("CAÑA", new(1), new(1)), admin: false));
        Assert.Throws<DomainException>(() => new Drink(Ana, "Nada", DrinkCategory.Beer, [], true));
        beer.ArchiveFormat(beer.Formats[1].Id, Now, admin: true);
        Assert.Throws<DomainException>(() => beer.Available(beer.Formats[1].Id));
        Assert.Equal(beer.Formats[0], beer.Available(beer.Formats[0].Id));
    }

    [Fact]
    public void Locales_repetidos_y_casas()
    {
        static string Key(Guid who, string name, VenueType type = VenueType.Bar, string? locality = null) =>
            Venue.KeyOf(who, new(name, type, locality));
        Assert.Equal(Key(Ana, "Bar Pepe", locality: "Ávila"), Key(Luis, " bar  pepé", VenueType.Pub, "avila"));
        Assert.NotEqual(Key(Ana, "Bar Pepe", locality: "Ávila"), Key(Ana, "Bar Pepe", locality: "Soria"));
        Assert.NotEqual(Key(Ana, "Casa", VenueType.Home), Key(Luis, "Casa", VenueType.Home));
        Assert.Throws<DomainException>(() => new Venue(Ana, new("···", VenueType.Bar)));

        var home = new Venue(Ana, new("Casa de Ana", VenueType.Home, null, new(40, -3)));
        Assert.Null(home.Coordinates);
        Assert.Equal(("Casa de Ana", "Una casa"), (home.NameFor(Ana), home.NameFor(Luis)));
        Assert.Throws<ForbiddenException>(() => home.Edit(Luis, false, new("Mía", VenueType.Home)));
        Assert.Throws<ForbiddenException>(() => home.Archive(false, Now));
    }

    [Fact]
    public void Sugerencias_para_apuntar_en_un_toque()
    {
        var (a, b, c, old) = (Id(1), Id(2), Id(3), Id(4));
        ConsumptionFact[] recent =
        [
            Fact(at: Now.AddDays(-1), format: a, quantity: 3),
            Fact(at: Now.AddMinutes(-119), format: b, venue: Bar),
            Fact(at: Now.AddDays(-61), format: old, quantity: 9),
        ];
        var s = QuickSuggestionService.Suggest(recent, [c, a], new HashSet<Guid> { a, b, c, old }, Now);
        Assert.Equal([a, b, c], s.FormatIds); // Primero la costumbre, después lo popular, y sin repetir.
        Assert.Equal((Bar, b), (s.VenueId, s.Last!.FormatId));
        Assert.Null(QuickSuggestionService.Suggest([Fact(at: Now.AddHours(-2), venue: Bar)], [], new HashSet<Guid>(), Now).VenueId);
        Assert.Empty(QuickSuggestionService.Suggest(recent, [c], new HashSet<Guid>(), Now).FormatIds); // Lo archivado no se ofrece.
    }

    [Fact]
    public void La_ruta_separa_volver_al_mismo_bar()
    {
        var route = NightRoute.Of([
            Fact(at: Now, venue: Bar),
            Fact(at: Now.AddHours(-3), venue: Bar),
            Fact(at: Now.AddHours(-2), venue: Bar),
            Fact(at: Now.AddHours(-1), venue: Pub),
            Fact(at: Now.AddMinutes(5)),
        ]);
        Assert.Equal([Bar, Pub, Bar, null], route.Select(s => s.VenueId));
        Assert.Equal((Now.AddHours(-3), Now.AddHours(-2), 2), (route[0].From, route[0].To, route[0].Drinks.Count));
    }
}
