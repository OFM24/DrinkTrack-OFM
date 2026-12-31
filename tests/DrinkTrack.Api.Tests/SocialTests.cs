using System.Text.Json.Nodes;
using static System.Net.HttpStatusCode;
using static DrinkTrack.Api.Tests.RecordTests;

namespace DrinkTrack.Api.Tests;

[Collection(ApiCollection.Name)]
public class SocialTests(ApiFactory api)
{
    private async Task<(Person Ana, Person Luis, Person Eva, string Group)> CrewAsync()
    {
        var (ana, luis, eva) = (await api.PersonAsync("Ana"), await api.PersonAsync("Luis"), await api.PersonAsync("Eva"));
        var group = await ana.SendAsync("/grupos", new { name = "Peña" });
        foreach (var p in new[] { luis, eva })
            await p.SendAsync("/grupos/entrar", new { code = group.Text("inviteCode").ToLowerInvariant() });
        return (ana, luis, eva, group.Text("id"));
    }

    private static object[] Row(JsonNode? r) => [r!["person"]!.Text("alias"), r!.Number("points"), r!.Number("gap")];

    [Fact]
    public async Task Lo_de_un_grupo_solo_lo_ven_sus_miembros()
    {
        var (ana, luis, _, group) = await CrewAsync();
        var other = await api.PersonAsync("Otro");
        Assert.Equal(3, (await luis.ReadAsync($"/grupos/{group}"))["members"]!.AsArray().Count);
        var party = (
            await ana.SendAsync(
                "/eventos",
                new
                {
                    name = "Secreto",
                    startsAt = DateTime.UtcNow,
                    endsAt = DateTime.UtcNow.AddHours(5),
                    groupId = group,
                }
            )
        ).Text("id");
        foreach (
            var path in new[]
            {
                $"/grupos/{group}",
                $"/ranking?grupo={group}",
                $"/actividad?grupo={group}",
                $"/rondas/balance?grupo={group}",
                $"/eventos/{party}",
                $"/ranking?evento={party}",
                $"/actividad?evento={party}",
            }
        )
        {
            Assert.Equal(NotFound, await other.GetStatusAsync(path));
            Assert.Equal(OK, await luis.GetStatusAsync(path));
        }
        Assert.Equal(NotFound, await other.PostStatusAsync($"/eventos/{party}/apuntarse"));
        Assert.Equal(
            NotFound,
            await other.PostStatusAsync(
                "/eventos",
                new
                {
                    name = "X",
                    startsAt = DateTime.UtcNow,
                    endsAt = DateTime.UtcNow.AddHours(5),
                    groupId = group,
                }
            )
        );
        Assert.DoesNotContain((await other.ReadAsync("/eventos")).AsArray(), e => e!.Text("id") == party);

        // Lo que toma Ana se ve en la actividad de todos, pero no en qué evento.
        var id = (await ana.DrinkAsync(await ana.Http.FormatAsync()))["consumption"]!;
        Assert.Equal("Secreto", id.Text("eventName"));
        Assert.Null(
            (await other.ReadAsync("/actividad"))["consumptions"]!.AsArray().Single(c => c!.Text("id") == id.Text("id"))!["eventName"]
        );

        Assert.Equal(Forbidden, await luis.DeleteAsync($"/grupos/{group}/miembros/{ana.Id}"));
        Assert.Equal(NoContent, await luis.DeleteAsync($"/grupos/{group}/miembros/{luis.Id}"));
        Assert.Equal(NotFound, await luis.GetStatusAsync($"/grupos/{group}"));
        Assert.Equal(NotFound, await luis.PostStatusAsync("/grupos/entrar", new { code = "NOEXISTE" }));
    }

    [Fact]
    public async Task Rondas_balance_y_anulacion()
    {
        var (ana, luis, eva, group) = await CrewAsync();
        var (tercio, bar) = (await ana.Http.FormatAsync(), await ana.VenueAsync("Bar " + Guid.NewGuid()));
        var round = await ana.SendAsync(
            "/rondas",
            new
            {
                formatId = tercio,
                people = new[] { ana.Id, luis.Id, eva.Id },
                groupId = group,
                venueId = bar,
                totalCost = 8.4,
            }
        );
        Assert.Equal(3, round["consumptions"]!.AsArray().Count);
        Assert.Equal("Ana", round["consumptions"]![1]!["invitedBy"]!.Text("alias"));
        Assert.Equal(
            Conflict,
            await ana.PostStatusAsync(
                "/rondas",
                new
                {
                    formatId = tercio,
                    people = new[] { luis.Id },
                    groupId = group,
                }
            )
        );

        var balance = await luis.ReadAsync($"/rondas/balance?grupo={group}");
        Assert.Equal(
            [("Ana", 2m), ("Eva", -1m), ("Luis", -1m)],
            balance["people"]!.AsArray().Select(b => (b!["person"]!.Text("alias"), b!.Number("net"))).OrderBy(b => b.Item1)
        );
        Assert.NotEqual("Ana", balance["nextToPay"]!.Text("alias"));
        Assert.Equal(8.4m, (await ana.ReadAsync("/inicio"))["limit"]!.Number("spent"));

        // Eva no se la tomó.
        var evas = round["consumptions"]!.AsArray().Single(c => c!["person"]!.Text("alias") == "Eva")!.Text("id");
        Assert.Equal(NoContent, await eva.DeleteAsync($"/consumiciones/{evas}"));
        Assert.Equal(
            1,
            (await luis.ReadAsync($"/rondas/balance?grupo={group}"))["people"]!
                .AsArray()
                .Single(b => b!["person"]!.Text("alias") == "Ana")!
                .Number("net")
        );

        Assert.Equal(Forbidden, await luis.DeleteAsync($"/rondas/{round.Text("id")}"));
        Assert.Equal(NoContent, await ana.DeleteAsync($"/rondas/{round.Text("id")}"));
        Assert.Equal(
            0,
            await api.QueryAsync<long>(
                $"SELECT (SELECT COUNT(*) FROM consumptions WHERE venue_id = '{bar}') + (SELECT COUNT(*) FROM round_recipients WHERE round_id = '{round.Text("id")}') + (SELECT COUNT(*) FROM venue_mayors WHERE venue_id = '{bar}' AND until IS NULL)"
            )
        );
        Assert.Null((await luis.ReadAsync($"/rondas/balance?grupo={group}"))["nextToPay"]);

        var stranger = await api.PersonAsync("Otro");
        Assert.Equal(
            Forbidden,
            await ana.PostStatusAsync(
                "/rondas",
                new
                {
                    formatId = tercio,
                    people = new[] { stranger.Id },
                    groupId = group,
                    confirmed = true,
                }
            )
        );
        Assert.Equal(
            Forbidden,
            await ana.PostStatusAsync(
                "/rondas",
                new
                {
                    formatId = tercio,
                    people = new[] { stranger.Id },
                    confirmed = true,
                }
            )
        );
        Assert.Equal(
            BadRequest,
            await ana.PostStatusAsync(
                "/rondas",
                new
                {
                    formatId = tercio,
                    people = new[] { ana.Id },
                    confirmed = true,
                }
            )
        );
        await ana.SendAsync(
            "/rondas",
            new
            {
                formatId = tercio,
                people = new[] { luis.Id },
                confirmed = true,
            }
        ); // Sin elegir grupo: comparten uno.
    }

    [Fact]
    public async Task Si_solo_queda_quien_invito_la_ronda_desaparece()
    {
        var (ana, luis, _, group) = await CrewAsync();
        var round = await ana.SendAsync(
            "/rondas",
            new
            {
                formatId = await ana.Http.FormatAsync(),
                people = new[] { ana.Id, luis.Id },
                groupId = group,
            }
        );
        Assert.Equal(NoContent, await luis.DeleteAsync($"/consumiciones/{round["consumptions"]![1]!.Text("id")}"));
        Assert.Equal(0, await api.QueryAsync<long>($"SELECT COUNT(*) FROM rounds WHERE id = '{round.Text("id")}'"));
        Assert.Equal(
            1,
            await api.QueryAsync<long>(
                $"SELECT COUNT(*) FROM consumptions WHERE id = '{round["consumptions"]![0]!.Text("id")}' AND round_id IS NULL"
            )
        ); // La de Ana se queda.
    }

    [Fact]
    public async Task Un_evento_se_llena_solo_y_se_cierra_con_su_resumen()
    {
        var (ana, luis, eva, group) = await CrewAsync();
        var party = (
            await ana.SendAsync(
                "/eventos",
                new
                {
                    name = "Fiestas",
                    startsAt = DateTime.UtcNow.AddHours(-1),
                    endsAt = DateTime.UtcNow.AddDays(2),
                    groupId = group,
                }
            )
        ).Text("id");
        await luis.SendAsync($"/eventos/{party}/apuntarse");
        var (tercio, copa, bar) = (
            await ana.Http.FormatAsync(),
            await ana.Http.FormatAsync("Gin-tonic", "Copa cargada"),
            await ana.VenueAsync("Bar " + Guid.NewGuid())
        );
        Assert.Equal("Fiestas", (await ana.ReadAsync("/inicio"))["event"]!.Text("name"));

        await ana.DrinkAsync(tercio, bar, quantity: 2); // Sin decir nada, cuentan.
        await luis.DrinkAsync(copa, bar, quantity: 2);
        await eva.DrinkAsync(copa, bar, quantity: 5); // No está apuntada.
        await ana.SendAsync(
            "/consumiciones",
            new
            {
                formatId = tercio,
                withoutEvent = true,
                confirmed = true,
            }
        );
        await ana.DrinkAsync(tercio, bar, DateTime.UtcNow.AddHours(-2)); // Antes de empezar.
        Assert.Equal(BadRequest, await eva.PostStatusAsync("/consumiciones", new { formatId = tercio, eventId = party }));
        Assert.Equal(
            [
                ["Luis", 12m, 0m],
                ["Ana", 6m, 6m],
            ],
            (await eva.ReadAsync($"/ranking?evento={party}")).AsArray().Select(Row)
        );

        Assert.Equal(Forbidden, await luis.PostStatusAsync($"/eventos/{party}/cerrar"));
        var summary = (await ana.SendAsync($"/eventos/{party}/cerrar"))["summary"]!;
        Assert.Equal(
            ("Luis", 12m, 4m, 1.26m, 2m),
            (
                summary["mvp"]!.Text("alias"),
                summary.Number("mvpPoints"),
                summary.Number("drinks"),
                summary.Number("liters"),
                summary.Number("participants")
            )
        );
        Assert.StartsWith("Bar ", summary.Text("topVenue"));
        Assert.Equal(BadRequest, await ana.PostStatusAsync($"/eventos/{party}/cerrar"));
        Assert.Contains((await luis.ReadAsync("/perfil"))["achievements"]!.AsArray(), a =>
            a!.Text("code") == "mvp-evento" && a!.Number("times") == 1
        );
        Assert.Contains((await eva.ReadAsync($"/actividad?grupo={group}"))["notices"]!.AsArray(), n =>
            n!.Text("kind") == "EventClosed" && n!.Text("eventName") == "Fiestas"
        );
        Assert.DoesNotContain((await (await api.PersonAsync("Otro")).ReadAsync("/actividad"))["notices"]!.AsArray(), n =>
            n!["eventId"]?.GetValue<string>() == party
        );
        Assert.Null((await ana.ReadAsync("/inicio"))["event"]);
        Assert.Equal(1, (await ana.ReadAsync($"/cara-a-cara/{luis.Id}"))["other"]!.Number("eventsWon"));
    }

    [Fact]
    public async Task Un_evento_que_termina_se_cierra_solo_y_una_vez()
    {
        var ana = await api.PersonAsync("Ana");
        var party = (
            await ana.SendAsync(
                "/eventos",
                new
                {
                    name = "Cena",
                    startsAt = DateTime.UtcNow,
                    endsAt = DateTime.UtcNow.AddHours(1),
                }
            )
        ).Text("id");
        await api.MaintainAsync(m => m.CloseExpiredEventsAsync());
        Assert.Equal("Active", (await ana.ReadAsync($"/eventos/{party}")).Text("status"));
        try
        {
            api.Clock.Ahead = TimeSpan.FromMinutes(61);
            await Task.WhenAll(api.MaintainAsync(m => m.CloseExpiredEventsAsync()), api.MaintainAsync(m => m.CloseExpiredEventsAsync())); // Dos versiones a la vez durante un despliegue.
        }
        finally
        {
            api.Clock.Ahead = default;
        }
        Assert.Equal("Closed", (await ana.ReadAsync($"/eventos/{party}")).Text("status"));
        Assert.Equal(1, await api.QueryAsync<long>($"SELECT COUNT(*) FROM notices WHERE event_id = '{party}'"));
    }

    [Fact]
    public async Task Alcalde_lider_y_lo_que_se_cuenta()
    {
        var (ana, luis, _, group) = await CrewAsync();
        var (tercio, bar) = (await ana.Http.FormatAsync(), await ana.VenueAsync("Bar " + Guid.NewGuid()));
        await ana.DrinkAsync(tercio, bar);
        await luis.DrinkAsync(tercio, bar); // Empata: sigue Ana.
        Assert.Equal("Ana", (await luis.ReadAsync($"/locales/{bar}"))["venue"]!["mayor"]!["person"]!.Text("alias"));
        var id = (await luis.DrinkAsync(tercio, bar))["consumption"]!.Text("id");
        var detail = await ana.ReadAsync($"/locales/{bar}");
        Assert.Equal(["Luis", "Ana"], detail["mayors"]!.AsArray().Select(m => m!["person"]!.Text("alias")));
        Assert.Equal(
            [
                ["Luis", 6m, 0m],
                ["Ana", 3m, 3m],
            ],
            detail["ranking"]!.AsArray().Select(Row)
        );

        var notices = (await ana.ReadAsync($"/actividad?grupo={group}"))["notices"]!.AsArray();
        Assert.Contains(notices, n =>
            n!.Text("kind") == "Mayor" && n!["person"]!.Text("alias") == "Luis" && n!["previous"]!.Text("alias") == "Ana"
        );
        Assert.Contains(notices, n =>
            n!.Text("kind") == "Leader" && n!["person"]!.Text("alias") == "Luis" && n!.Text("groupName") == "Peña"
        );

        await luis.DeleteAsync($"/consumiciones/{id}"); // Al deshacer, empatan, y el que está es Luis.
        Assert.Equal("Luis", (await ana.ReadAsync($"/locales/{bar}"))["venue"]!["mayor"]!["person"]!.Text("alias"));
        try
        {
            api.Clock.Ahead = TimeSpan.FromDays(91);
            await api.MaintainAsync(m => m.RefreshMayorsAsync()); // Los puntos caducan.
        }
        finally
        {
            api.Clock.Ahead = default;
        }
        Assert.Equal(0, await api.QueryAsync<long>($"SELECT COUNT(*) FROM venue_mayors WHERE venue_id = '{bar}' AND until IS NULL"));
    }

    [Fact]
    public async Task Ranking_por_periodo_categoria_y_grupo()
    {
        var (ana, luis, eva, group) = await CrewAsync();
        var (tercio, chupito) = (await ana.Http.FormatAsync(), await ana.Http.FormatAsync("Tequila", "Chupito"));
        await ana.DrinkAsync(tercio);
        await luis.DrinkAsync(chupito, quantity: 2);
        await luis.DrinkAsync(tercio, at: Night(300, 23), quantity: 10);
        await (await api.PersonAsync("Otro")).DrinkAsync(tercio, quantity: 9);
        async Task<object[][]> Rank(string query) => [.. (await eva.ReadAsync($"/ranking?grupo={group}&{query}")).AsArray().Select(Row)];
        Assert.Equal(
            [
                ["Luis", 4m, 0m],
                ["Ana", 3m, 1m],
            ],
            await Rank("periodo=Tonight")
        );
        Assert.Equal(
            [
                ["Luis", 34m, 0m],
                ["Ana", 3m, 31m],
            ],
            await Rank("periodo=AllTime")
        );
        Assert.Equal(
            [
                ["Luis", 4m, 0m],
            ],
            await Rank("periodo=Week&categoria=Shot")
        );
        Assert.Equal(
            [
                ["Ana", 3m, 0m],
            ],
            await Rank("periodo=Tonight&categoria=Beer")
        );
        Assert.Contains((await eva.ReadAsync("/ranking?periodo=Tonight")).AsArray(), r => r!["person"]!.Text("alias") == "Otro");
        Assert.Equal("Cerveza", (await luis.ReadAsync($"/ranking?grupo={group}&periodo=AllTime"))[0]!.Text("favoriteDrink"));
        Assert.Equal(BadRequest, await eva.GetStatusAsync("/ranking?periodo=Siglo"));
    }

    [Fact]
    public async Task Ruta_logros_cara_a_cara_y_resumen()
    {
        var (ana, luis) = (await api.PersonAsync("Ana"), await api.PersonAsync("Luis"));
        var tercio = await ana.Http.FormatAsync();
        var bars = new List<string>();
        foreach (var n in new[] { "Uno", "Dos", "Tres" })
            bars.Add(await ana.VenueAsync($"{n} {Guid.NewGuid()}"));
        await ana.DrinkAsync(tercio, bars[0], Night(3, 21));
        await ana.DrinkAsync(tercio, bars[1], Night(3, 23));
        var last = await ana.DrinkAsync(tercio, bars[2], Night(3, 4)); // Las 4 de la madrugada: la misma noche.
        Assert.Equal(["ruteros", "ultimo-en-pie"], last["unlocked"]!.AsArray().Select(a => a!.Text("code")).Order());
        await luis.DrinkAsync(tercio, bars[1], Night(3, 22));

        var night = (await ana.ReadAsync("/noches")).AsArray().Single()!;
        Assert.Equal((9m, 3m), (night.Number("points"), night.Number("venues")));
        Assert.Equal(bars, (await ana.ReadAsync($"/noches/{night.Text("date")}"))["stops"]!.AsArray().Select(s => s!.Text("venueId")));

        var versus = await ana.ReadAsync($"/cara-a-cara/{luis.Id}");
        Assert.Equal((9m, 3m, 1m), (versus["me"]!.Number("points"), versus["other"]!.Number("points"), versus.Number("sharedNights")));
        Assert.StartsWith("Dos ", versus["sharedVenues"]!.AsArray().Single()!.GetValue<string>());
        Assert.Equal(BadRequest, await ana.GetStatusAsync($"/cara-a-cara/{ana.Id}"));
        Assert.Equal(NotFound, await ana.GetStatusAsync($"/cara-a-cara/{Guid.NewGuid()}"));

        var day = DateOnly.Parse(night.Text("date"));
        var year = await ana.ReadAsync($"/resumen?anio={day.Year}");
        Assert.Equal(
            (9m, 0.99m, "Cerveza", "Luis", 1m),
            (
                year.Number("points"),
                year.Number("liters"),
                year.Text("topDrink"),
                year["bestCompanion"]!.Text("alias"),
                year.Number("companionNights")
            )
        );
        Assert.Equal(3, year["drinksByMonth"]![day.Month - 1]!.GetValue<int>());
        Assert.Equal(9, (await ana.ReadAsync($"/resumen?anio={day.Year}&mes={day.Month}")).Number("points"));
        Assert.Equal(BadRequest, await ana.GetStatusAsync("/resumen?anio=2026&mes=13"));
    }

    [Fact]
    public async Task La_actividad_se_pide_por_partes_sin_perder_nada()
    {
        var (ana, luis, eva, group) = await CrewAsync();
        var tercio = await ana.Http.FormatAsync();
        for (var i = 0; i < 28; i++)
            await ana.DrinkAsync(tercio, at: DateTime.UtcNow.AddMinutes(-10 - i));
        await luis.DrinkAsync(tercio);
        await ana.SendAsync(
            "/rondas",
            new
            {
                formatId = tercio,
                people = new[] { ana.Id, luis.Id, eva.Id },
                groupId = group,
            }
        );
        var seen = new List<string>();
        string? before = null;
        do
        {
            var page = await eva.ReadAsync($"/actividad?grupo={group}{(before is null ? "" : "&antes=" + Uri.EscapeDataString(before))}");
            seen.AddRange(page["consumptions"]!.AsArray().Select(c => c!.Text("id")));
            before = page["before"]?.GetValue<string>();
        } while (before is not null);
        Assert.Equal((32, 32), (seen.Count, seen.Distinct().Count()));
    }

    [Fact]
    public async Task El_grupo_se_borra_al_irse_el_ultimo()
    {
        var ana = await api.PersonAsync("Ana");
        var group = (await ana.SendAsync("/grupos", new { name = "Sola" })).Text("id");
        await ana.PutAsync(
            "/perfil",
            new
            {
                alias = "Ana",
                defaultGroupId = group,
                limitPeriod = "Night",
            }
        );
        await ana.SendAsync(
            "/eventos",
            new
            {
                name = "Fiesta",
                startsAt = DateTime.UtcNow,
                endsAt = DateTime.UtcNow.AddHours(1),
                groupId = group,
            }
        );
        await ana.DrinkAsync(await ana.Http.FormatAsync());
        Assert.Equal(NoContent, await ana.DeleteAsync($"/grupos/{group}/miembros/{ana.Id}"));
        Assert.Empty((await ana.ReadAsync("/grupos")).AsArray());
        Assert.Null((await ana.ReadAsync("/inicio"))["defaultGroupId"]);
        Assert.Equal(3, (await ana.ReadAsync("/perfil")).Number("points")); // Lo apuntado se conserva.
    }

    [Fact]
    public async Task Dos_administradores_a_la_vez_no_dejan_el_grupo_sin_ninguno()
    {
        var (ana, luis, eva) = (await api.PersonAsync("Ana"), await api.PersonAsync("Luis"), await api.PersonAsync("Eva"));
        var orphans = new List<string>();
        for (var i = 0; i < 20; i++)
        {
            var group = await ana.SendAsync("/grupos", new { name = "Peña" });
            var path = $"/grupos/{group.Text("id")}/miembros";
            foreach (var p in new[] { luis, eva })
                await p.SendAsync("/grupos/entrar", new { code = group.Text("inviteCode") });
            await ana.PutAsync($"{path}/{luis.Id}", new { role = "Admin" });
            // Unas veces dejan de serlo los dos y otras se van los dos, y queda Eva.
            var leaving = i % 2 == 1;
            await Task.WhenAll(
                new[] { ana, luis }.Select(p =>
                    leaving ? p.DeleteAsync($"{path}/{p.Id}") : p.PutStatusAsync($"{path}/{p.Id}", new { role = "Member" })
                )
            );
            if (
                await api.QueryAsync<long>($"SELECT COUNT(*) FROM group_members WHERE group_id = '{group.Text("id")}' AND role = 'Admin'")
                == 0
            )
                orphans.Add(leaving ? "irse" : "degradarse");
        }
        Assert.Empty(orphans);
    }

    [Fact]
    public async Task Quien_entra_mientras_se_va_el_ultimo_no_se_queda_sin_grupo()
    {
        var (ana, luis) = (await api.PersonAsync("Ana"), await api.PersonAsync("Luis"));
        for (var i = 0; i < 20; i++)
        {
            var group = await ana.SendAsync("/grupos", new { name = "Peña" });
            var path = $"/grupos/{group.Text("id")}";
            var (join, leave) = (
                luis.PostStatusAsync("/grupos/entrar", new { code = group.Text("inviteCode") }),
                ana.DeleteAsync($"{path}/miembros/{ana.Id}")
            );
            Assert.Equal(NoContent, await leave);
            // O ha llegado antes de que se fuera, y ahora lo lleva él, o ya no había grupo.
            if (await join == OK)
                Assert.True((await luis.ReadAsync(path))["isAdmin"]!.GetValue<bool>());
            else
                Assert.Equal((NotFound, NotFound), (await join, await luis.GetStatusAsync(path)));
        }
    }
}
