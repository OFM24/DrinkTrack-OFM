using System.Net;
using System.Text.Json.Serialization;
using Artifact.DrinkTrack.MySql;
using Artifact.DrinkTrack.MySql.Migrations;
using DrinkTrack.Api;
using DrinkTrack.Api.Adapters;
using DrinkTrack.Api.Endpoints;
using DrinkTrack.Api.Security;
using DrinkTrack.Application;
using DrinkTrack.Domain.Common;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.HttpOverrides;

var builder = WebApplication.CreateBuilder(args);

// Secretos de Docker o Kubernetes montados como ficheros, por ejemplo /run/secrets/DrinkTrack__MasterKey.
builder.Configuration.AddKeyPerFile("/run/secrets", optional: true);
var services = builder.Services;

services.AddOptions<DrinkTrackOptions>().BindConfiguration("DrinkTrack").ValidateDataAnnotations().ValidateOnStart();
var options = builder.Configuration.GetSection("DrinkTrack").Get<DrinkTrackOptions>() ?? new();
options.Proxies.RemoveAll(string.IsNullOrWhiteSpace); // docker-compose pasa vacío lo que no se define.
if (!options.Sso.IsComplete)
    throw new InvalidOperationException("DrinkTrack:Sso necesita Authority (una URL), ClientId y ClientSecret: solo se entra por el SSO.");
if (options.Drop.Url is { } drop && !(drop.IsAbsoluteUri && (drop.Scheme == Uri.UriSchemeHttps || builder.Environment.IsDevelopment())))
    throw new InvalidOperationException("DrinkTrack:Drop:Url debe ser una dirección completa con https: con cada foto viaja un token.");
builder.WebHost.ConfigureKestrel(k =>
{
    k.AddServerHeader = false;
    k.Limits.MaxRequestBodySize = 1024 * 1024;
});

services.AddDrinkTrackMySql(builder.Configuration);
services.AddDrinkTrackApplication();
services.AddSingleton(new NightCalendar(options.NightCutoffHour));
DropPhotos.Add(services, options.Drop);
if (options.Maintenance)
    services.AddHostedService<MaintenanceWorker>();
services.AddScoped<AccessSessions>();
services
    .AddAuthentication()
    .AddScheme<AuthenticationSchemeOptions, SessionHandler>(AccessSessions.Scheme, null)
    .AddSso(options, builder.Environment.IsDevelopment());
services
    .AddAuthorizationBuilder()
    .AddPolicy(AccessSessions.Scheme, p => p.AddAuthenticationSchemes(AccessSessions.Scheme).RequireAuthenticatedUser());
if (options.Proxies.Count > 0)
    services.Configure<ForwardedHeadersOptions>(o =>
    {
        o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        o.ForwardLimit = null; // Recorre la cadena mientras cada salto sea un proxy conocido.
        o.KnownIPNetworks.Clear();
        o.KnownProxies.Clear();
        foreach (var text in options.Proxies)
            o.KnownIPNetworks.Add(
                System.Net.IPNetwork.Parse(text.Contains('/') ? text : $"{text}/{IPAddress.Parse(text).GetAddressBytes().Length * 8}")
            );
    });

services.AddContract();
services.AddProblemDetails();
services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
    o.SerializerOptions.Converters.Add(new UtcDateTimeConverter());
    // Un cuerpo al que le faltan datos obligatorios se rechaza con un 400.
    o.SerializerOptions.RespectNullableAnnotations = true;
    o.SerializerOptions.RespectRequiredConstructorParameters = true;
});
services.Configure<RouteHandlerOptions>(o => o.ThrowOnBadRequest = false); // Igual en Development que en producción.

var app = builder.Build();
BrowserStateProtection.From(options.MasterKey); // Una clave maestra mal puesta debe fallar al arrancar, no al entrar alguien.
if (options.ApplyMigrations)
{
    var database = app.Services.GetRequiredService<DataBaseInitializer>();
    // Si arrancan varias instancias a la vez, lo hace una y las demás esperan.
    await database.EnExclusivaAsync(() =>
    {
        database.Aplicar();
        return Task.CompletedTask;
    });
}

if (options.Proxies.Count > 0)
    app.UseForwardedHeaders();
if (options.PublicUrl is { } publicUrl)
    app.Use(
        (http, next) =>
        {
            (http.Request.Scheme, http.Request.Host) = (publicUrl.Scheme, HostString.FromUriComponent(publicUrl));
            return next(http);
        }
    );
app.UseExceptionHandler();
app.UseStatusCodePages();
app.Use(
    (http, next) =>
    {
        var headers = http.Response.Headers;
        headers.ContentSecurityPolicy = "default-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'self'";
        headers.XContentTypeOptions = "nosniff";
        headers["Referrer-Policy"] = "no-referrer";
        headers.CacheControl = http.Request.Path.StartsWithSegments("/api") ? "no-store" : "no-cache";
        return next(http);
    }
);
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<DomainErrors>();
app.MapApi();
app.MapSso();
if (app.Environment.IsDevelopment())
    app.MapOpenApi("/contrato.json");
app.MapHealthChecks("/health");
app.MapHealthChecks("/health/live", new() { Predicate = _ => false }); // El proceso responde, sin mirar la BD.
app.Run();

public partial class Program;
