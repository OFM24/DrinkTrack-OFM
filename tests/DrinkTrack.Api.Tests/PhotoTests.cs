using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using static System.Net.HttpStatusCode;

namespace DrinkTrack.Api.Tests;

/// <summary>Las fotos viven en Drop. Nadie de estas pruebas tiene acceso a Drop: solo a DrinkTrack.</summary>
[Collection(ApiCollection.Name)]
public class PhotoTests(ApiFactory api)
{
    private static Task<HttpResponseMessage> PutAsync(Person who, string consumption, string file = "foto") =>
        who.Http.PutAsync($"/api/consumiciones/{consumption}/foto", new ByteArrayContent(Encoding.UTF8.GetBytes(file)));

    private static async Task<string> DrinkAsync(Person who) =>
        (await who.DrinkAsync(await who.Http.FormatAsync()))["consumption"]!.Text("id");

    private static async Task<string> DetailAsync(HttpResponseMessage response) =>
        JsonNode.Parse(await response.Content.ReadAsStringAsync())!.Text("detail");

    private async Task LaterAsync(TimeSpan wait)
    {
        api.Clock.Ahead += wait;
        try
        {
            await api.MaintainAsync(m => m.DeletePhotosAsync());
        }
        finally
        {
            api.Clock.Ahead -= wait;
        }
    }

    [Fact]
    public async Task Se_pone_la_ven_los_demas_se_cambia_y_se_quita()
    {
        var (ana, luis) = (await api.PersonAsync(), await api.PersonAsync("Luis"));
        Assert.True((await ana.ReadAsync("/sesion"))["hasPhotos"]!.GetValue<bool>());
        var id = await DrinkAsync(ana);
        var first = (await PutAsync(ana, id, "foto 1").JsonAsync()).Text("photoId");
        Assert.Equal("foto 1", Encoding.UTF8.GetString(api.Drop.Photos[Guid.Parse(first)]));

        var seen = (await luis.ReadAsync("/actividad"))["consumptions"]!.AsArray().Single(c => c!.Text("id") == id)!;
        Assert.Equal(first, seen.Text("photoId"));
        Assert.Equal("foto 1-miniatura", await luis.Http.GetStringAsync($"/api/consumiciones/{id}/foto/{first}/miniatura"));
        var view = await luis.Http.GetAsync($"/api/consumiciones/{id}/foto/{first}/vista");
        Assert.Equal(("image/webp", true), (view.Content.Headers.ContentType!.MediaType, view.Headers.CacheControl!.Private));
        Assert.Equal(NotFound, await luis.GetStatusAsync($"/consumiciones/{id}/foto/{first}/original")); // Lleva la ubicación: no se reparte.
        Assert.Equal(Unauthorized, (await api.Anonymous().GetAsync($"/api/consumiciones/{id}/foto/{first}/vista")).StatusCode);

        var second = (await PutAsync(ana, id, "foto 2").JsonAsync()).Text("photoId");
        Assert.NotEqual(first, second);
        Assert.Equal(NotFound, await luis.GetStatusAsync($"/consumiciones/{id}/foto/{first}/vista"));
        await LaterAsync(TimeSpan.Zero);
        Assert.False(api.Drop.Photos.ContainsKey(Guid.Parse(first)));
        Assert.True(api.Drop.Photos.ContainsKey(Guid.Parse(second)));

        var without = await ana.Http.DeleteAsync($"/api/consumiciones/{id}/foto").JsonAsync();
        Assert.Null(without["photoId"]);
        await LaterAsync(TimeSpan.Zero);
        Assert.False(api.Drop.Photos.ContainsKey(Guid.Parse(second)));
        Assert.NotNull((await PutAsync(ana, id, "foto 3").JsonAsync())["photoId"]); // Y se puede volver a poner.
        await LaterAsync(TimeSpan.FromHours(1)); // Una foto puesta no es de las que sobran, por mucho que pase.
        Assert.Contains(api.Drop.Photos.Values, p => Encoding.UTF8.GetString(p) == "foto 3");
    }

    [Fact]
    public async Task Solo_la_pone_y_la_quita_quien_se_la_tomo()
    {
        var (ana, luis) = (await api.PersonAsync(), await api.PersonAsync("Luis", admin: true));
        var id = await DrinkAsync(ana);
        var before = api.Drop.Photos.Count;
        Assert.Equal(Forbidden, (await PutAsync(luis, id)).StatusCode);
        Assert.Equal(before, api.Drop.Photos.Count); // Ni llega a enviarse.
        await PutAsync(ana, id).JsonAsync();
        Assert.Equal(Forbidden, await luis.DeleteAsync($"/consumiciones/{id}/foto"));
        Assert.Equal(NotFound, (await PutAsync(ana, Guid.NewGuid().ToString())).StatusCode);
        ana.Http.DefaultRequestHeaders.Remove("X-Requested-With");
        Assert.Equal(BadRequest, (await PutAsync(ana, id)).StatusCode); // Un formulario de otro sitio no puede.
    }

    [Fact]
    public async Task Al_borrar_la_consumicion_o_anular_la_ronda_se_va_su_foto()
    {
        var (ana, luis) = (await api.PersonAsync(), await api.PersonAsync("Luis"));
        var id = await DrinkAsync(ana);
        var alone = Guid.Parse((await PutAsync(ana, id).JsonAsync()).Text("photoId"));
        Assert.Equal(NoContent, await ana.DeleteAsync($"/consumiciones/{id}"));

        var group = await ana.SendAsync("/grupos", new { name = "Peña de fotos" });
        await luis.SendAsync("/grupos/entrar", new { code = group.Text("inviteCode") });
        var round = await ana.SendAsync(
            "/rondas",
            new
            {
                formatId = await ana.Http.FormatAsync(),
                people = new[] { ana.Id, luis.Id },
                groupId = group.Text("id"),
                confirmed = true,
            }
        );
        var his = round["consumptions"]!.AsArray().Single(c => c!["person"]!.Text("id") == luis.Id)!.Text("id");
        var shared = Guid.Parse((await PutAsync(luis, his).JsonAsync()).Text("photoId"));
        Assert.Equal(NoContent, await ana.DeleteAsync($"/rondas/{round.Text("id")}"));

        Assert.True(api.Drop.Photos.ContainsKey(alone) && api.Drop.Photos.ContainsKey(shared)); // Todavía: lo hace el mantenimiento.
        api.Drop.Broken = ServiceUnavailable;
        try
        {
            await Assert.ThrowsAnyAsync<Exception>(() => LaterAsync(TimeSpan.Zero));
        }
        finally
        {
            api.Drop.Broken = null;
        }
        await LaterAsync(TimeSpan.Zero); // Cuando Drop vuelve, se pone al día.
        Assert.False(api.Drop.Photos.ContainsKey(alone) || api.Drop.Photos.ContainsKey(shared));
    }

    [Fact]
    public async Task Si_algo_falla_se_explica_y_no_queda_ninguna_suelta()
    {
        var ana = await api.PersonAsync();
        var id = await DrinkAsync(ana);
        var bad = await PutAsync(ana, id, "un virus");
        Assert.Equal((BadRequest, "El archivo no es una foto que se admita."), (bad.StatusCode, await DetailAsync(bad)));
        Assert.Equal(BadRequest, (await PutAsync(ana, id, "")).StatusCode);

        foreach (var status in new[] { InternalServerError, Unauthorized })
        {
            api.Drop.Broken = status;
            try
            {
                var down = await PutAsync(ana, id);
                Assert.Equal(ServiceUnavailable, down.StatusCode);
                Assert.DoesNotContain("Drop", await DetailAsync(down));
                Assert.Equal(OK, await ana.GetStatusAsync("/actividad")); // Lo demás sigue.
            }
            finally
            {
                api.Drop.Broken = null;
            }
        }

        // Borra la bebida mientras se está enviando su foto.
        var lost = Guid.Empty;
        api.Drop.Stored = async photo =>
        {
            lost = photo;
            await LaterAsync(TimeSpan.Zero);
            Assert.True(api.Drop.Photos.ContainsKey(photo)); // El mantenimiento no toca la que está en camino.
            await ana.DeleteAsync($"/consumiciones/{id}");
        };
        try
        {
            Assert.Equal(NotFound, (await PutAsync(ana, id)).StatusCode);
        }
        finally
        {
            api.Drop.Stored = null;
        }
        Assert.True(api.Drop.Photos.ContainsKey(lost));
        await LaterAsync(TimeSpan.FromMinutes(31));
        Assert.False(api.Drop.Photos.ContainsKey(lost));
        Assert.Equal(0, await api.QueryAsync<int>($"SELECT COUNT(*) FROM discarded_photos WHERE photo_id = '{lost}'"));
    }

    [Fact]
    public async Task Dos_a_la_vez_dejan_una_y_la_otra_se_borra()
    {
        var ana = await api.PersonAsync();
        var id = await DrinkAsync(ana);
        var photos = (await Task.WhenAll(Enumerable.Range(0, 4).Select(i => PutAsync(ana, id, $"foto {i}").JsonAsync())))
            .Select(c => Guid.Parse(c.Text("photoId")))
            .ToList();
        await LaterAsync(TimeSpan.FromHours(1));
        var kept = Assert.Single(photos, api.Drop.Photos.ContainsKey);
        Assert.Equal(OK, await ana.GetStatusAsync($"/consumiciones/{id}/foto/{kept}/vista"));
    }

    [Fact]
    public async Task Sin_Drop_configurado_no_se_ofrecen_y_lo_demas_funciona()
    {
        await using var alone = api.With(new() { ["DrinkTrack:Drop:Url"] = "" });
        var ana = await alone.PersonAsync();
        Assert.False((await ana.ReadAsync("/sesion"))["hasPhotos"]!.GetValue<bool>());
        var id = await DrinkAsync(ana);
        Assert.Equal(ServiceUnavailable, (await PutAsync(ana, id)).StatusCode);
        await alone.MaintainAsync(m => m.DeletePhotosAsync());
    }
}
