using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Web;
using DrinkTrack.Api.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.AspNetCore.Server.Kestrel.Https;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Sso.Cliente;
using static System.Net.HttpStatusCode;

namespace DrinkTrack.Api.Tests;

[Collection(ApiCollection.Name)]
public class AccessTests(ApiFactory api)
{
    [Fact]
    public async Task Entrar_por_el_SSO_enlaza_con_el_usuario_de_CORE_sin_copiar_sus_datos()
    {
        var id = Guid.NewGuid();
        var ana = await api.PersonAsync(id: id);
        Assert.Equal("Ana Núñez", (await ana.ReadAsync("/sesion")).Text("alias"));
        await ana.PutAsync(
            "/perfil",
            new
            {
                alias = "Anita",
                unitsLimit = 5,
                limitPeriod = "Week",
            }
        );
        Assert.Equal(ana.Id, (await api.PersonAsync("Ana N. Pérez", id)).Id); // La segunda vez es la misma, y manda el alias que eligió.
        Assert.Equal("Anita", (await ana.ReadAsync("/sesion")).Text("alias"));
        Assert.NotEqual(id.ToString(), ana.Id); // El GUID de CORE no se enseña.
        Assert.Equal(1, await api.QueryAsync<long>($"SELECT COUNT(*) FROM participants WHERE core_user_id = '{id}'"));
        Assert.Equal(
            0,
            await api.QueryAsync<long>(
                "SELECT COUNT(*) FROM information_schema.columns WHERE table_schema = DATABASE() AND column_name REGEXP 'email|mail|password|user_name|full_name'"
            )
        );
    }

    [Fact]
    public async Task El_rol_de_administrador_llega_del_SSO()
    {
        Assert.False((await (await api.PersonAsync()).ReadAsync("/sesion"))["isAdmin"]!.GetValue<bool>());
        Assert.True((await (await api.PersonAsync(admin: true)).ReadAsync("/sesion"))["isAdmin"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Sin_el_permiso_de_la_aplicacion_no_se_entra()
    {
        var http = api.Anonymous();
        Assert.Equal("/#/acceso/sin-permiso", await api.EnterAsync(http, Guid.NewGuid()));
        Assert.Equal("/#/acceso/sin-permiso", await api.EnterAsync(http, Guid.NewGuid(), "Ana", "s", "otro-rol"));
        Assert.Equal(Unauthorized, await http.GetAsync("/api/sesion").StatusAsync());
        Assert.Equal(
            "/#/acceso/sin-permiso",
            (await http.GetAsync("/api/sso/vuelta?error=access_denied&state=x")).Headers.Location!.ToString()
        );
        Assert.Equal("/#/acceso/error", (await http.GetAsync("/api/sso/vuelta?code=robado&state=inventado")).Headers.Location!.ToString());
    }

    [Fact]
    public async Task Un_token_de_identidad_sin_la_firma_del_SSO_no_abre_sesion()
    {
        static string B64(object o) => Base64UrlEncoder.Encode(JsonSerializer.Serialize(o));
        string Signed(Dictionary<string, object> c, SecurityKey key, string algorithm = SecurityAlgorithms.RsaSha256) =>
            new JsonWebTokenHandler().CreateToken(
                new SecurityTokenDescriptor
                {
                    Issuer = FakeSso.Url,
                    Audience = "drinktrack",
                    Expires = DateTime.UtcNow.AddMinutes(5),
                    SigningCredentials = new(key, algorithm),
                    Claims = c,
                }
            );
        var attacks = new Dictionary<string, Func<Dictionary<string, object>, string>>
        {
            ["sin firma"] = c => $"{B64(new { alg = "none", typ = "JWT" })}.{Signed(c, api.Sso.Key).Split('.')[1]}.",
            ["firma vacía"] = c => Signed(c, api.Sso.Key) is var t ? t[..(t.LastIndexOf('.') + 1)] : "",
            ["HS256 con la clave pública"] = c =>
                Signed(
                    c,
                    new SymmetricSecurityKey(api.Sso.Key.Rsa.ExportSubjectPublicKeyInfo()) { KeyId = "k1" },
                    SecurityAlgorithms.HmacSha256
                ),
            ["otra clave con el mismo nombre"] = c => Signed(c, new RsaSecurityKey(RSA.Create(2048)) { KeyId = "k1" }),
        };
        var opened = new List<string>();
        try
        {
            foreach (var (name, forge) in attacks)
            {
                api.Sso.Forge = forge;
                var http = api.Anonymous();
                if (
                    await api.EnterAsync(http, Guid.NewGuid(), "Ana", "s", "miembro") != "/#/acceso/error"
                    || await http.GetAsync("/api/sesion").StatusAsync() != Unauthorized
                )
                    opened.Add(name);
            }
        }
        finally
        {
            api.Sso.Forge = null;
        }
        Assert.Empty(opened);
    }

    [Fact]
    public async Task Los_cambios_exigen_sesion_y_cabecera_propia()
    {
        Assert.Equal(Unauthorized, await api.Anonymous().GetAsync("/api/bebidas").StatusAsync());
        var http = (await api.PersonAsync()).Http;
        http.DefaultRequestHeaders.Remove("X-Requested-With");
        Assert.Equal(BadRequest, await http.PostAsJsonAsync("/api/consumiciones", new { }).StatusAsync());
    }

    [Fact]
    public async Task Salir_y_el_cierre_en_el_SSO_cierran_la_sesion()
    {
        var http = (await api.PersonAsync()).Http;
        await http.DeleteAsync("/api/sesion").JsonAsync();
        Assert.Equal(Unauthorized, await http.GetAsync("/api/sesion").StatusAsync());

        var (first, second) = (api.Anonymous(), api.Anonymous());
        await api.EnterAsync(first, Guid.NewGuid(), "Ana", "sesion-1", "miembro");
        await api.EnterAsync(second, Guid.NewGuid(), "Ana", "sesion-2", "miembro");
        async Task<HttpStatusCode> Notify(string token) =>
            await api.Anonymous().PostAsync("/api/sso/cierre", new FormUrlEncodedContent([new("logout_token", token)])).StatusAsync();
        Assert.Equal(BadRequest, await Notify("inventado"));
        Assert.Equal(BadRequest, await Notify(api.Sso.LogoutToken("sesion-1", audience: "otra-app")));
        Assert.Equal(BadRequest, await Notify(api.Sso.LogoutToken("sesion-1", withEvent: false)));
        Assert.Equal(BadRequest, await Notify(api.Sso.LogoutToken("sesion-1", type: "JWT")));
        Assert.Equal(OK, await first.GetAsync("/api/sesion").StatusAsync());
        Assert.Equal(OK, await Notify(api.Sso.LogoutToken("sesion-1")));
        Assert.Equal(Unauthorized, await first.GetAsync("/api/sesion").StatusAsync());
        Assert.Equal(OK, await second.GetAsync("/api/sesion").StatusAsync());
    }

    [Fact]
    public async Task La_sesion_caduca_y_en_la_base_de_datos_solo_esta_su_hash()
    {
        var http = api.Anonymous();
        var user = Guid.NewGuid();
        var back = await api.EnterAsync(http, user, roles: "miembro");
        Assert.Equal("/", back);
        Assert.Equal(
            64,
            await api.QueryAsync<long>(
                $"SELECT LENGTH(s.hash) FROM access_sessions s JOIN participants p ON p.id = s.participant_id WHERE p.core_user_id = '{user}'"
            )
        );
        try
        {
            api.Clock.Ahead = TimeSpan.FromMinutes(119);
            Assert.Equal(OK, await http.GetAsync("/api/sesion").StatusAsync());
            api.Clock.Ahead = TimeSpan.FromMinutes(120) + TimeSpan.FromSeconds(1);
            Assert.Equal(Unauthorized, await http.GetAsync("/api/sesion").StatusAsync());
        }
        finally
        {
            api.Clock.Ahead = default;
        }
    }

    [Fact]
    public async Task Las_direcciones_de_vuelta_usan_la_publica_aunque_el_proxy_la_pierda()
    {
        await using var other = api.With(new() { ["DrinkTrack:PublicUrl"] = "https://fit.example.com:7443/" });
        var go = await other.Anonymous().GetAsync("/api/sso/entrar");
        Assert.Equal(
            "https://fit.example.com:7443/api/sso/vuelta",
            HttpUtility.ParseQueryString(go.Headers.Location!.Query)["redirect_uri"]
        );
    }

    [Fact]
    public async Task Con_una_autoridad_propia_solo_se_acepta_lo_que_ella_firma()
    {
        using var authority = Certificate("CN=Autoridad de prueba", null);
        using var other = Certificate("CN=Otra autoridad", null);
        using var server = Certificate("CN=localhost", authority);
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseKestrelHttpsConfiguration().ConfigureKestrel(k => k.Listen(IPAddress.Loopback, 0, l => l.UseHttps(server)));
        await using var app = builder.Build();
        app.MapGet("/", () => "ok");
        await app.StartAsync();
        var url = $"https://localhost:{new Uri(app.Urls.Single()).Port}/";
        async Task<string> Get(string ca)
        {
            using var http = new HttpClient(AccesoSso.ConfiandoEn(ca));
            return await http.GetStringAsync(url);
        }

        Assert.Equal("ok", await Get(authority.ExportCertificatePem()));
        Assert.Equal("ok", await Get(Convert.ToBase64String(authority.RawData))); // En una línea, como cabe en una variable de entorno.
        await Assert.ThrowsAsync<HttpRequestException>(() => Get(other.ExportCertificatePem()));
        Assert.Throws<InvalidOperationException>(() => AccesoSso.ConfiandoEn("no es un certificado"));
    }

    private static X509Certificate2 Certificate(string name, X509Certificate2? issuer)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest(name, key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(issuer is null, false, 0, true));
        var from = DateTimeOffset.UtcNow.AddDays(-1);
        var to = issuer?.NotAfter ?? DateTimeOffset.UtcNow.AddDays(1);
        if (issuer is null)
            return request.CreateSelfSigned(from, to);
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName("localhost");
        request.CertificateExtensions.Add(names.Build());
        using var signed = request.Create(issuer, from, to, [1, 2, 3, 4]);
        using var withKey = signed.CopyWithPrivateKey(key);
        return X509CertificateLoader.LoadPkcs12(withKey.Export(X509ContentType.Pkcs12), null); // Windows no usa claves efímeras en TLS.
    }

    [Fact]
    public async Task Salud_y_cabeceras_de_seguridad()
    {
        var response = await api.Anonymous().GetAsync("/health");
        Assert.Equal(OK, response.StatusCode);
        Assert.Contains("default-src 'self'", response.Headers.GetValues("Content-Security-Policy").Single());
    }
}
