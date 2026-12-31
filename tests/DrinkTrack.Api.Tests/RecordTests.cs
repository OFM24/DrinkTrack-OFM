using System.Text.Json.Nodes;
using DrinkTrack.Domain.Common;
using static System.Net.HttpStatusCode;

namespace DrinkTrack.Api.Tests;

[Collection(ApiCollection.Name)]
public class RecordTests(ApiFactory api)
{
    /// <summary>Hora de Madrid de hace unas noches. Las de madrugada son del día siguiente en el calendario.</summary>
    internal static DateTime Night(int daysAgo, int hour)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Madrid");
        var day = new NightCalendar().NightOf(DateTime.UtcNow).Value.AddDays(hour < 6 ? 1 - daysAgo : -daysAgo);
        return TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(new(hour, 0)), zone);
    }

    private static IEnumerable<string> Codes(JsonNode result) => result["unlocked"]!.AsArray().Select(a => a!.Text("code"));

    [Fact]
    public async Task El_catalogo_cumple_sus_reglas_y_los_scripts_se_pueden_repetir()
    {
        var admin = await api.PersonAsync(admin: true);
        var catalog = (await admin.ReadAsync("/bebidas")).AsArray().Where(d => d!.Text("id").StartsWith("0d000000")).ToList();
        Assert.Equal(
            ["Beer", "Cider", "Liqueur", "Mixed", "Shot", "Vermouth", "Wine"],
            catalog.Select(d => d!.Text("category")).Distinct().Order()
        );
        var formats = catalog.SelectMany(d => d!["formats"]!.AsArray()).ToList();
        Assert.True(catalog.Count >= 30 && formats.Count >= 60);
        Assert.All(formats, f =>
            Assert.Equal(
                Points.Suggested(AlcoholMetricsService.Of(new((int)f!.Number("volumeMl")), new(f!.Number("alcoholPercentage")))).Value,
                (int)f!.Number("points")
            )
        );

        // Un administrador cambia los puntos de una, y repetir los scripts no lo deshace.
        var (drink, format) = (catalog[^1]!.Text("id"), catalog[^1]!["formats"]![0]!.Text("id"));
        await admin.PutAsync(
            $"/bebidas/{drink}/formatos/{format}",
            new
            {
                name = "Copa",
                volumeMl = 50,
                alcoholPercentage = 38,
                points = 7,
            }
        );
        async Task<string> Counts() =>
            await api.QueryAsync<string>(
                "SELECT CONCAT_WS(',', (SELECT COUNT(*) FROM drinks), (SELECT COUNT(*) FROM drink_formats), (SELECT COUNT(*) FROM achievements), (SELECT COUNT(*) FROM turns))"
            );
        var before = await Counts();
        var assembly = typeof(Artifact.DrinkTrack.MySql.ServiceExtensions).Assembly;
        foreach (var name in assembly.GetManifestResourceNames().Where(n => n.EndsWith(".sql")).Order())
        {
            using var script = new StreamReader(assembly.GetManifestResourceStream(name)!);
            await using var connection = new MySqlConnector.MySqlConnection(api.Connection);
            await connection.OpenAsync();
            await using var command = new MySqlConnector.MySqlCommand(await script.ReadToEndAsync(), connection);
            await command.ExecuteNonQueryAsync();
        }
        Assert.Equal(before, await Counts());
        Assert.Equal(7, await api.QueryAsync<int>($"SELECT points FROM drink_formats WHERE id = '{format}'"));
    }

    [Fact]
    public async Task Los_nombres_del_catalogo_estan_normalizados_como_los_nuevos()
    {
        await using var connection = new MySqlConnector.MySqlConnection(api.Connection);
        await connection.OpenAsync();
        await using var command = new MySqlConnector.MySqlCommand("SELECT name, normalized_name FROM drinks", connection);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            Assert.Equal(Text.Normalize(reader.GetString(0)), reader.GetString(1));
    }

    [Fact]
    public async Task Apuntar_repetir_corregir_y_deshacer()
    {
        var ana = await api.PersonAsync();
        var home = await ana.ReadAsync("/inicio");
        Assert.Equal(5, home["quick"]!.AsArray().Count); // Sin costumbre, uno de cada tipo.
        Assert.Null(home["last"]);

        var (tercio, bar) = (await ana.Http.FormatAsync(), await ana.VenueAsync("Bar " + Guid.NewGuid()));
        var first = await ana.SendAsync(
            "/consumiciones",
            new
            {
                formatId = tercio,
                venueId = bar,
                price = 2.5,
            }
        );
        Assert.Equal(
            ("Cerveza", 3m, 2.5m),
            (first["consumption"]!.Text("drinkName"), first["consumption"]!.Number("points"), first["consumption"]!.Number("price"))
        );
        Assert.Contains("estreno", Codes(first));
        Assert.Contains("alcalde", Codes(first)); // Primera y única en el bar.

        Assert.Equal(Conflict, await ana.PostStatusAsync("/consumiciones", new { formatId = tercio })); // Doble toque.
        var second = await ana.SendAsync(
            "/consumiciones",
            new
            {
                formatId = tercio,
                quantity = 2,
                confirmed = true,
            }
        );
        Assert.Empty(Codes(second));

        home = await ana.ReadAsync("/inicio");
        Assert.Equal((tercio, 9m, 3m), (home["last"]!.Text("formatId"), home.Number("tonightPoints"), home.Number("tonightDrinks")));
        Assert.Equal(tercio, home["quick"]![0]!.Text("formatId"));

        var id = second["consumption"]!.Text("id");
        var corrected = await ana.PutAsync(
            $"/consumiciones/{id}",
            new
            {
                quantity = 1,
                at = Night(1, 23),
                venueId = bar,
                price = 3,
            }
        );
        Assert.Equal((3m, bar), (corrected.Number("points"), corrected.Text("venueId")));
        Assert.Equal(NoContent, await ana.DeleteAsync($"/consumiciones/{id}"));
        Assert.Equal(NotFound, await ana.DeleteAsync($"/consumiciones/{id}"));
        Assert.Equal(3, (await ana.ReadAsync("/perfil")).Number("points"));
        Assert.Contains((await ana.ReadAsync("/perfil"))["achievements"]!.AsArray(), a =>
            a!.Text("code") == "estreno" && a!["unlockedAt"] is not null
        );
    }

    [Fact]
    public async Task Lo_de_los_demas_no_se_toca_ni_se_ve_lo_que_gastan()
    {
        var (ana, luis) = (await api.PersonAsync(), await api.PersonAsync("Luis"));
        var tercio = await ana.Http.FormatAsync();
        var id = (await ana.SendAsync("/consumiciones", new { formatId = tercio, price = 9.99 }))["consumption"]!.Text("id");
        Assert.Equal(Forbidden, await luis.DeleteAsync($"/consumiciones/{id}"));
        Assert.Equal(Forbidden, await luis.PutStatusAsync($"/consumiciones/{id}", new { quantity = 1, at = DateTime.UtcNow }));
        Assert.Null((await luis.ReadAsync("/actividad"))["consumptions"]!.AsArray().Single(c => c!.Text("id") == id)!["price"]);
        Assert.Equal(
            BadRequest,
            await ana.PostStatusAsync(
                "/consumiciones",
                new
                {
                    formatId = tercio,
                    price = -1,
                    confirmed = true,
                }
            )
        );
        Assert.Equal(
            BadRequest,
            await ana.PostStatusAsync(
                "/consumiciones",
                new
                {
                    formatId = tercio,
                    quantity = 99,
                    confirmed = true,
                }
            )
        );
        Assert.Equal(
            BadRequest,
            await ana.PostStatusAsync(
                "/consumiciones",
                new
                {
                    formatId = tercio,
                    at = DateTime.UtcNow.AddHours(1),
                    confirmed = true,
                }
            )
        );
        Assert.Equal(NotFound, await ana.PostStatusAsync("/consumiciones", new { formatId = Guid.NewGuid() }));
        Assert.Equal(
            NotFound,
            await ana.PostStatusAsync(
                "/consumiciones",
                new
                {
                    formatId = tercio,
                    venueId = Guid.NewGuid(),
                    confirmed = true,
                }
            )
        );
    }

    [Fact]
    public async Task Yo_tambien_y_las_reacciones()
    {
        var (ana, luis) = (await api.PersonAsync(), await api.PersonAsync("Luis"));
        var bar = await ana.VenueAsync("Bar " + Guid.NewGuid());
        var id = (await ana.DrinkAsync(await ana.Http.FormatAsync("Vermut", "Vaso"), bar, quantity: 3))["consumption"]!.Text("id");
        var mine = (await luis.SendAsync($"/consumiciones/{id}/yo-tambien"))["consumption"]!;
        Assert.Equal(
            ("Vermut", "Vaso", bar, 1m, true),
            (
                mine.Text("drinkName"),
                mine.Text("formatName"),
                mine.Text("venueId"),
                mine.Number("quantity"),
                mine["isMine"]!.GetValue<bool>()
            )
        );
        Assert.Equal(Conflict, await luis.PostStatusAsync($"/consumiciones/{id}/yo-tambien"));

        await ana.PutAsync($"/consumiciones/{id}/reaccion", new { type = "Cheers" });
        await luis.PutAsync($"/consumiciones/{id}/reaccion", new { type = "Cheers" });
        var reactions = (await luis.PutAsync($"/consumiciones/{id}/reaccion", new { type = "Fire" }))["reactions"]!.AsArray();
        Assert.Equal(
            [("Cheers", 1m, false), ("Fire", 1m, true)],
            reactions.Select(r => (r!.Text("type"), r!.Number("count"), r!["mine"]!.GetValue<bool>()))
        );
        Assert.Single((await luis.PutAsync($"/consumiciones/{id}/reaccion", new { type = (string?)null }))["reactions"]!.AsArray());
    }

    [Fact]
    public async Task Los_que_apuntan_a_la_vez_no_se_pisan()
    {
        var team = new List<Person>();
        for (var i = 0; i < 6; i++)
            team.Add(await api.PersonAsync("P" + i)); // El SSO de mentira solo atiende a uno cada vez.
        var (tercio, bar) = (await team[0].Http.FormatAsync(), await team[0].VenueAsync("Bar " + Guid.NewGuid()));
        var all = await Task.WhenAll(
            team.SelectMany(p =>
                Enumerable.Range(0, 4).Select(_ => p.PostStatusAsync("/consumiciones", new { formatId = tercio, venueId = bar }))
            )
        );
        Assert.Equal((6, 18), (all.Count(s => s == OK), all.Count(s => s == Conflict))); // De cada uno entra una: las otras son doble toque.
        Assert.Equal(1, await api.QueryAsync<long>($"SELECT COUNT(*) FROM venue_mayors WHERE venue_id = '{bar}' AND until IS NULL"));
        Assert.Equal(6, await api.QueryAsync<long>($"SELECT COUNT(*) FROM consumptions WHERE venue_id = '{bar}'"));
    }

    [Fact]
    public async Task Los_locales_no_se_duplican_y_las_casas_son_privadas()
    {
        var (ana, luis, name) = (await api.PersonAsync(), await api.PersonAsync("Luis"), Guid.NewGuid().ToString("N"));
        var bar = (
            await ana.SendAsync(
                "/locales",
                new
                {
                    name = "Bar Pepé " + name,
                    type = "Bar",
                    locality = "Ávila",
                    latitude = 40.65,
                    longitude = -4.7,
                }
            )
        ).Text("id");
        Assert.Equal(
            bar,
            (
                await luis.SendAsync(
                    "/locales",
                    new
                    {
                        name = " bar  pepe " + name,
                        type = "Pub",
                        locality = "avila",
                    }
                )
            ).Text("id")
        );
        Assert.Equal(Forbidden, await luis.PutStatusAsync($"/locales/{bar}", new { name = "Mío", type = "Bar" }));
        Assert.Equal(Forbidden, await ana.PutStatusAsync($"/locales/{bar}/archivado", new { archived = true }));
        Assert.Equal(
            BadRequest,
            await ana.PostStatusAsync(
                "/locales",
                new
                {
                    name = "Medio",
                    type = "Bar",
                    latitude = 40,
                }
            )
        );

        var house = (
            await ana.SendAsync(
                "/locales",
                new
                {
                    name = "Casa de Ana",
                    type = "Home",
                    latitude = 40,
                    longitude = -4,
                }
            )
        ).Text("id");
        Assert.Equal(0, await api.QueryAsync<long>($"SELECT COUNT(latitude) FROM venues WHERE id = '{house}'"));
        Assert.NotEqual(house, (await luis.SendAsync("/locales", new { name = "Casa de Ana", type = "Home" })).Text("id"));
        Assert.DoesNotContain((await luis.ReadAsync("/locales")).AsArray(), v => v!.Text("id") == house);
        Assert.Equal(NotFound, await luis.GetStatusAsync($"/locales/{house}"));
        var id = (await ana.DrinkAsync(await ana.Http.FormatAsync(), house))["consumption"]!.Text("id");
        async Task<(string, bool)> SeenBy(Person who)
        {
            var c = (await who.ReadAsync("/actividad"))["consumptions"]!.AsArray().Single(c => c!.Text("id") == id)!;
            return (c.Text("venueName"), c["isVenuePrivate"]!.GetValue<bool>());
        }
        Assert.Equal(("Una casa", true), await SeenBy(luis));
        Assert.Equal(("Casa de Ana", false), await SeenBy(ana));

        // Una ronda en casa de Ana: en la ruta de Luis sale la parada, pero no se puede abrir.
        var group = await ana.SendAsync("/grupos", new { name = "Casa" });
        await luis.SendAsync("/grupos/entrar", new { code = group.Text("inviteCode") });
        await ana.SendAsync(
            "/rondas",
            new
            {
                formatId = await ana.Http.FormatAsync(),
                people = new[] { luis.Id },
                venueId = house,
                confirmed = true,
            }
        );
        var night = (await luis.ReadAsync("/noches"))[0]!.Text("date");
        var stop = (await luis.ReadAsync($"/noches/{night}"))["stops"]!.AsArray().Single()!;
        Assert.Equal(("Una casa", true), (stop.Text("venueName"), stop["isPrivate"]!.GetValue<bool>()));
        Assert.Equal(0, await api.QueryAsync<long>($"SELECT COUNT(*) FROM venue_mayors WHERE venue_id = '{house}'")); // Una casa no se disputa.

        var admin = await api.PersonAsync(admin: true);
        await admin.PutAsync($"/locales/{bar}/archivado", new { archived = true });
        Assert.Equal(
            BadRequest,
            await ana.PostStatusAsync(
                "/consumiciones",
                new
                {
                    formatId = await ana.Http.FormatAsync(),
                    venueId = bar,
                    confirmed = true,
                }
            )
        );
    }

    [Fact]
    public async Task Bebidas_propias_y_permisos()
    {
        var (ana, admin, name) = (await api.PersonAsync(), await api.PersonAsync(admin: true), "Licor " + Guid.NewGuid().ToString("N"));
        var drink = await ana.SendAsync(
            "/bebidas",
            new
            {
                name,
                category = "Shot",
                formats = new[]
                {
                    new
                    {
                        name = "Chupito",
                        volumeMl = 30,
                        alcoholPercentage = 40,
                    },
                },
            }
        );
        Assert.Equal(2, drink["formats"]![0]!.Number("points"));
        Assert.Equal(
            Conflict,
            await ana.PostStatusAsync(
                "/bebidas",
                new
                {
                    name = name.ToUpperInvariant(),
                    category = "Shot",
                    formats = new[]
                    {
                        new
                        {
                            name = "x",
                            volumeMl = 30,
                            alcoholPercentage = 40,
                        },
                    },
                }
            )
        );
        var (id, format) = (drink.Text("id"), drink["formats"]![0]!.Text("id"));
        Assert.Equal(
            Forbidden,
            await ana.PostStatusAsync(
                $"/bebidas/{id}/formatos",
                new
                {
                    name = "Trampa",
                    volumeMl = 30,
                    alcoholPercentage = 40,
                    points = 100,
                }
            )
        );
        Assert.Equal(Forbidden, await ana.PutStatusAsync($"/bebidas/{id}/archivada", new { archived = true }));

        await ana.DrinkAsync(format);
        await admin.PutAsync(
            $"/bebidas/{id}/formatos/{format}",
            new
            {
                name = "Chupito",
                volumeMl = 60,
                alcoholPercentage = 40,
                points = 50,
            }
        );
        Assert.Equal(2, (await ana.ReadAsync("/perfil")).Number("points")); // Lo de antes vale lo que valía.
        await admin.PutAsync($"/bebidas/{id}/archivada", new { archived = true });
        Assert.DoesNotContain((await ana.ReadAsync("/bebidas")).AsArray(), d => d!.Text("id") == id);
        Assert.Equal(BadRequest, await ana.PostStatusAsync("/consumiciones", new { formatId = format, confirmed = true }));
    }

    [Fact]
    public async Task El_aviso_personal_no_bloquea()
    {
        var ana = await api.PersonAsync();
        var tercio = await ana.Http.FormatAsync();
        Assert.Null((await ana.DrinkAsync(tercio))["limit"]!["level"]);
        await ana.PutAsync(
            "/perfil",
            new
            {
                alias = "Ana",
                unitsLimit = 3,
                limitPeriod = "Night",
            }
        );
        Assert.Equal("Near", (await ana.DrinkAsync(tercio))["limit"]!.Text("level")); // 2,6 de 3 UBE.
        Assert.Equal("Over", (await ana.DrinkAsync(tercio))["limit"]!.Text("level"));
        Assert.Equal(BadRequest, await ana.PutStatusAsync("/perfil", new { alias = "", limitPeriod = "Night" }));
    }
}
