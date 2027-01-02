using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;

namespace DrinkTrack.Api.Tests;

/// <summary>La API de fotos de Drop-OFM en memoria. Solo atiende a quien trae el token que da el SSO de prueba.</summary>
public sealed class FakeDrop : HttpMessageHandler
{
    public const string Url = "https://drop.test/";
    public ConcurrentDictionary<Guid, byte[]> Photos { get; } = [];

    /// <summary>Si no es null, contesta esto a todo.</summary>
    public HttpStatusCode? Broken { get; set; }

    /// <summary>Se llama cuando ya la tiene y antes de contestar.</summary>
    public Func<Guid, Task>? Stored { get; set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        if (Broken is { } status)
            return new(status);
        if (request.Headers.Authorization?.ToString() != $"Bearer {FakeSso.AppToken}")
            return new(HttpStatusCode.Unauthorized);
        var path = request.RequestUri!.AbsoluteUri.Replace(Url + "api/aplicaciones/fotos/", "").Split('/');
        var id = Guid.Parse(path[0]);
        if (request.Method == HttpMethod.Put)
        {
            var file = await request.Content!.ReadAsByteArrayAsync(ct);
            Assert.Equal(file.Length, request.Content.Headers.ContentLength);
            if (!file.AsSpan().StartsWith("foto"u8))
                return new(HttpStatusCode.BadRequest)
                {
                    Content = JsonContent.Create(new { detail = "El archivo no es una foto que se admita." }),
                };
            Assert.True(Photos.TryAdd(id, file));
            if (Stored is not null)
                await Stored(id);
            return new(HttpStatusCode.Created);
        }
        if (request.Method == HttpMethod.Delete)
        {
            Photos.TryRemove(id, out _);
            return new(HttpStatusCode.NoContent);
        }
        if (!Photos.TryGetValue(id, out var saved))
            return new(HttpStatusCode.NotFound);
        var content = new ByteArrayContent([.. saved, .. System.Text.Encoding.ASCII.GetBytes("-" + path[1])]);
        content.Headers.ContentType = new("image/webp");
        return new(HttpStatusCode.OK) { Content = content };
    }
}
