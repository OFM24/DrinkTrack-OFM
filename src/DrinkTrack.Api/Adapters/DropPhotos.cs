using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using DrinkTrack.Application.Ports;
using DrinkTrack.Domain.Common;
using Microsoft.AspNetCore.Mvc;
using Sso.Cliente;

namespace DrinkTrack.Api.Adapters;

/// <summary>
/// Las fotos se guardan en Drop-OFM. Se entra como aplicación, con el token que le da el SSO a DrinkTrack: quien las sube y quien las ve no necesitan
/// acceso a Drop.
/// </summary>
public class DropPhotos(HttpClient http, ILogger<DropPhotos> log) : IPhotoStorage
{
    public bool IsAvailable => true;

    public static void Add(IServiceCollection services, DropOptions options)
    {
        if (options.Url is not { } url)
        {
            services.AddSingleton<IPhotoStorage, NoPhotos>();
            return;
        }
        var client = services.AddHttpClient<IPhotoStorage, DropPhotos>(c =>
        {
            c.BaseAddress = new(new Uri(url.AbsoluteUri.TrimEnd('/') + "/"), "api/aplicaciones/fotos/");
            c.Timeout = TimeSpan.FromMinutes(10); // Con mala cobertura, una foto tarda. Es lo que tarda en llegar, porque se envía según llega.
        });
        client.AddTokenAplicacion();
        if (options.CaCertificate.Length > 0)
            client.ConfigurePrimaryHttpMessageHandler(() => AccesoSso.ConfiandoEn(options.CaCertificate));
    }

    public async Task StoreAsync(Guid photo, Stream content, long length, CancellationToken ct = default)
    {
        using var body = new StreamContent(content);
        body.Headers.ContentLength = length;
        body.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream"); // El formato lo mira Drop en el contenido.
        using var request = new HttpRequestMessage(HttpMethod.Put, $"{photo}") { Content = body };
        using var response = await SendAsync(request, ct);
        if (response.StatusCode == HttpStatusCode.BadRequest) // Dice qué le pasa a la foto.
            throw new DomainException(
                (await response.Content.ReadFromJsonAsync<ProblemDetails>(ct))?.Detail ?? "La foto no se puede guardar."
            );
        Demand(response);
    }

    public async Task<PhotoFile> OpenAsync(Guid photo, PhotoSize size, CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{photo}/{(size == PhotoSize.Thumbnail ? "miniatura" : "vista")}");
        var response = await SendAsync(request, ct);
        try
        {
            if (response.StatusCode == HttpStatusCode.NotFound)
                throw new NotFoundException("Esa foto ya no está.");
            Demand(response);
            // Al soltar el contenido se suelta también la conexión.
            return new(await response.Content.ReadAsStreamAsync(ct), response.Content.Headers.ContentType?.MediaType ?? "image/webp");
        }
        catch
        {
            response.Dispose();
            throw;
        }
    }

    public async Task DeleteAsync(Guid photo, CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, $"{photo}");
        using var response = await SendAsync(request, ct);
        Demand(response);
    }

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        try
        {
            return await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        }
        catch (Exception ex)
            when (ex is HttpRequestException or IOException or InvalidOperationException or OperationCanceledException
                && !ct.IsCancellationRequested
            )
        {
            throw Down(ex, "no responde");
        }
    }

    private void Demand(HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode)
            throw Down(
                null,
                response.StatusCode == HttpStatusCode.Unauthorized
                    ? "no reconoce a esta aplicación. ¿Tiene la audiencia de Drop en el SSO?"
                    : $"ha contestado {(int)response.StatusCode}"
            );
    }

    private UnavailableException Down(Exception? cause, string reason)
    {
        log.LogWarning(cause, "Drop {Reason}", reason);
        return new("Ahora no se puede usar lo de las fotos. Prueba dentro de un rato.", cause);
    }

    private sealed class NoPhotos : IPhotoStorage
    {
        public bool IsAvailable => false;

        public Task StoreAsync(Guid photo, Stream content, long length, CancellationToken ct = default) => throw None();

        public Task<PhotoFile> OpenAsync(Guid photo, PhotoSize size, CancellationToken ct = default) => throw None();

        public Task DeleteAsync(Guid photo, CancellationToken ct = default) => throw None();

        private static UnavailableException None() => new("Aquí no se pueden guardar fotos.");
    }
}
