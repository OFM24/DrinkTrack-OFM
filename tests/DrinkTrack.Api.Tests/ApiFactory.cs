using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Web;
using Artifact.DrinkTrack.MySql.Context;
using DrinkTrack.Application;
using DrinkTrack.Application.Ports;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using MySqlConnector;
using Testcontainers.MySql;

namespace DrinkTrack.Api.Tests;

[CollectionDefinition(Name)]
public class ApiCollection : ICollectionFixture<ApiFactory>
{
    public const string Name = "api";
}

/// <summary>
/// La aplicación completa con una base de datos vacía. Usa el servidor de DRINKTRACK_TEST_MYSQL (cadena sin base de datos)
/// o, si no está definida, un contenedor de Docker.
/// </summary>
public class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private MySqlContainer? _container;
    public string Connection { get; private set; } = "";
    private Dictionary<string, string> _settings = [];
    public FakeSso Sso { get; } = new();
    public FakeDrop Drop { get; } = new();
    public Clock Clock { get; } = new();

    public async Task InitializeAsync()
    {
        var server = Environment.GetEnvironmentVariable("DRINKTRACK_TEST_MYSQL");
        if (string.IsNullOrEmpty(server))
        {
            _container = new MySqlBuilder("mysql:8.4").WithUsername("root").Build();
            await _container.StartAsync();
            server = _container.GetConnectionString();
        }
        Connection = new MySqlConnectionStringBuilder(server)
        {
            Database = "drinktrack_test_" + Guid.NewGuid().ToString("N"),
        }.ConnectionString;
    }

    /// <summary>Otra instancia con la misma base de datos y ajustes distintos.</summary>
    public ApiFactory With(Dictionary<string, string> settings) => new() { Connection = Connection, _settings = settings };

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        foreach (
            var (key, value) in new Dictionary<string, string>
            {
                ["ConnectionStrings:DrinkTrack"] = Connection,
                ["DrinkTrack:MasterKey"] = Convert.ToBase64String(new byte[32]),
                ["DrinkTrack:Sso:Authority"] = FakeSso.Url,
                ["DrinkTrack:Sso:ClientId"] = "drinktrack",
                ["DrinkTrack:Sso:ClientSecret"] = "secreto-sso",
                ["DrinkTrack:Maintenance"] = "false",
                ["DrinkTrack:Drop:Url"] = FakeDrop.Url,
            }.Concat(_settings)
        )
            builder.UseSetting(key, value);
        builder.ConfigureTestServices(s =>
        {
            s.AddSingleton<TimeProvider>(Clock);
            s.AddHttpClient(nameof(IPhotoStorage)).ConfigurePrimaryHttpMessageHandler(() => Drop);
            s.PostConfigure<OpenIdConnectOptions>("Sso", o =>
            {
                o.Backchannel = new HttpClient(Sso);
                o.ConfigurationManager = new ConfigurationManager<OpenIdConnectConfiguration>(
                    FakeSso.Url + ".well-known/openid-configuration",
                    new OpenIdConnectConfigurationRetriever(),
                    o.Backchannel
                );
            });
        });
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await using (var scope = Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<DrinkTrackDbContext>().Database.EnsureDeletedAsync();
        await base.DisposeAsync();
        if (_container is not null)
            await _container.DisposeAsync();
    }

    public HttpClient Anonymous()
    {
        var http = CreateClient(new() { AllowAutoRedirect = false });
        http.DefaultRequestHeaders.Add("X-Requested-With", "tests");
        return http;
    }

    /// <summary>Va al SSO y vuelve, como un navegador. Devuelve a dónde acaba.</summary>
    public async Task<string> EnterAsync(HttpClient http, Guid user, string name = "Ana Núñez", string session = "s", params string[] roles)
    {
        var go = await http.GetAsync("/api/sso/entrar");
        Assert.Equal(HttpStatusCode.Redirect, go.StatusCode);
        var q = HttpUtility.ParseQueryString(go.Headers.Location!.Query);
        Assert.Equal(
            ("code", "drinktrack", "S256", "openid profile roles"),
            (q["response_type"], q["client_id"], q["code_challenge_method"], q["scope"])
        );
        (Sso.Person, Sso.Nonce, Sso.Challenge) = ((user, name, roles, session), q["nonce"], q["code_challenge"]);
        return (await http.GetAsync($"/api/sso/vuelta?code=codigo&state={Uri.EscapeDataString(q["state"]!)}")).Headers.Location!.ToString();
    }

    /// <summary>Una persona nueva con la sesión abierta.</summary>
    public async Task<Person> PersonAsync(string name = "Ana Núñez", Guid? id = null, bool admin = false)
    {
        var http = Anonymous();
        Assert.Equal("/", await EnterAsync(http, id ?? Guid.NewGuid(), name, Guid.NewGuid().ToString(), admin ? "admin" : "miembro"));
        return new(http, (await http.ReadAsync("/sesion")).Text("id"));
    }

    public async Task<Maintenance> MaintainAsync(Func<Maintenance, Task> work)
    {
        await using var scope = Services.CreateAsyncScope();
        var maintenance = scope.ServiceProvider.GetRequiredService<Maintenance>();
        await work(maintenance);
        return maintenance;
    }

    public async Task<T> QueryAsync<T>(string sql)
    {
        await using var connection = new MySqlConnection(Connection);
        await connection.OpenAsync();
        await using var command = new MySqlCommand(sql, connection);
        return (T)Convert.ChangeType((await command.ExecuteScalarAsync())!, typeof(T));
    }
}

public static class HttpExtensions
{
    public static async Task<JsonNode> JsonAsync(this Task<HttpResponseMessage> request)
    {
        var response = await request;
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {text}");
        return text.Length == 0 ? new JsonObject() : JsonNode.Parse(text)!;
    }

    public static Task<JsonNode> ReadAsync(this HttpClient http, string path) => http.GetAsync("/api" + path).JsonAsync();

    public static Task<JsonNode> SendAsync(this HttpClient http, string path, object? body = null) =>
        http.PostAsJsonAsync("/api" + path, body ?? new { }).JsonAsync();

    public static async Task<HttpStatusCode> StatusAsync(this Task<HttpResponseMessage> request) => (await request).StatusCode;

    /// <summary>El identificador de un formato del catálogo.</summary>
    public static async Task<string> FormatAsync(this HttpClient http, string drink = "Cerveza", string format = "Tercio o mediana") =>
        (await http.ReadAsync("/bebidas")).AsArray().Single(d => d!.Text("name") == drink)!["formats"]!
            .AsArray()
            .Single(f => f!.Text("name") == format)!
            .Text("id");

    public static string Text(this JsonNode node, string property) => node[property]!.GetValue<string>();

    public static decimal Number(this JsonNode node, string property) => node[property]!.GetValue<decimal>();
}

/// <summary>Alguien con su sesión.</summary>
public sealed record Person(HttpClient Http, string Id)
{
    public Task<JsonNode> ReadAsync(string path) => Http.ReadAsync(path);

    public Task<JsonNode> SendAsync(string path, object? body = null) => Http.SendAsync(path, body);

    public Task<JsonNode> PutAsync(string path, object body) => Http.PutAsJsonAsync("/api" + path, body).JsonAsync();

    public Task<HttpStatusCode> PostStatusAsync(string path, object? body = null) =>
        Http.PostAsJsonAsync("/api" + path, body ?? new { }).StatusAsync();

    public Task<HttpStatusCode> PutStatusAsync(string path, object body) => Http.PutAsJsonAsync("/api" + path, body).StatusAsync();

    public Task<HttpStatusCode> DeleteAsync(string path) => Http.DeleteAsync("/api" + path).StatusAsync();

    public Task<HttpStatusCode> GetStatusAsync(string path) => Http.GetAsync("/api" + path).StatusAsync();

    public async Task<string> VenueAsync(string name, string type = "Bar") => (await SendAsync("/locales", new { name, type })).Text("id");

    public Task<JsonNode> DrinkAsync(string format, string? venue = null, DateTime? at = null, int quantity = 1) =>
        SendAsync(
            "/consumiciones",
            new
            {
                formatId = format,
                venueId = venue,
                at,
                quantity,
                confirmed = true,
            }
        );
}

/// <summary>El reloj de verdad, que se puede adelantar.</summary>
public sealed class Clock : TimeProvider
{
    public TimeSpan Ahead { get; set; }

    public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + Ahead;
}
