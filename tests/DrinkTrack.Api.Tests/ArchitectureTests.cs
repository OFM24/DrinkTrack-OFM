using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace DrinkTrack.Api.Tests;

public class ArchitectureTests
{
    /// <summary>
    /// La API entra por los casos de uso: los puertos son para ellos y para los adaptadores. Hoy no hay excepciones; si hace falta una, que se
    /// diga aquí cuál y por qué.
    /// </summary>
    [Fact]
    public void La_API_no_usa_los_puertos_de_persistencia()
    {
        using var assembly = new PEReader(File.OpenRead(typeof(Program).Assembly.Location));
        var metadata = assembly.GetMetadataReader();
        var used = metadata
            .TypeReferences.Select(metadata.GetTypeReference)
            .Select(t => (Namespace: metadata.GetString(t.Namespace), Name: metadata.GetString(t.Name)))
            .ToList();
        Assert.Contains(used, t => t.Namespace == "DrinkTrack.Application"); // Si no, no estaría mirando donde debe.
        Assert.Empty(used.Where(t => t.Namespace == "DrinkTrack.Domain.Ports").Select(t => t.Name));
    }
}
