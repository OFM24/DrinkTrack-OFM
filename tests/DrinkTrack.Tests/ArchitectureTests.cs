using System.Reflection;
using System.Runtime.CompilerServices;
using System.Xml.Linq;
using Artifact.DrinkTrack.MySql.Context;
using DrinkTrack.Application;
using DrinkTrack.Domain.Common;
using DrinkTrack.Domain.Consumptions;

namespace DrinkTrack.Tests;

public class ArchitectureTests
{
    private static readonly Assembly Domain = typeof(Consumption).Assembly;

    [Fact]
    public void El_dominio_no_depende_de_nada()
    {
        Assert.All(Domain.GetReferencedAssemblies(), a => Assert.StartsWith("System.", a.Name));
        Assert.Empty(References("DrinkTrack.Domain")); // Una referencia sin usar no aparece en el ensamblado.
    }

    [Fact]
    public void Los_casos_de_uso_solo_dependen_del_dominio_y_de_abstracciones()
    {
        string[] allowed =
        [
            "DrinkTrack.Domain",
            "Microsoft.Extensions.DependencyInjection.Abstractions",
            "Microsoft.Extensions.Logging.Abstractions",
        ];
        Assert.All(typeof(ConsumptionLog).Assembly.GetReferencedAssemblies().Select(a => a.Name!).Where(n => !n.StartsWith("System.")), n =>
            Assert.Contains(n, allowed)
        );
        Assert.All(References("DrinkTrack.Application"), r => Assert.Contains(r, allowed));
    }

    [Fact]
    public void La_persistencia_solo_conoce_el_dominio() =>
        Assert.Equal(
            ["DrinkTrack.Domain"],
            typeof(DrinkTrackDbContext).Assembly.GetReferencedAssemblies().Select(r => r.Name!).Where(n => n.Contains("DrinkTrack"))
        );

    [Fact]
    public void El_estado_del_dominio_no_se_puede_cambiar_desde_fuera()
    {
        var open = Domain
            .GetExportedTypes()
            .SelectMany(t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Where(p =>
                p.SetMethod is { IsPublic: true } set && !set.ReturnParameter.GetRequiredCustomModifiers().Contains(typeof(IsExternalInit))
            )
            .Select(p => $"{p.DeclaringType!.Name}.{p.Name}");
        Assert.Empty(open);
        Assert.All(Domain.GetExportedTypes().Where(t => t.IsSubclassOf(typeof(AggregateRoot))), t =>
            Assert.DoesNotContain(t.GetConstructors(), c => c.GetParameters().Length == 0)
        );
    }

    private static IEnumerable<string> References(string project, [CallerFilePath] string path = "") =>
        XDocument
            .Load(Path.Combine(Path.GetDirectoryName(path)!, "..", "..", "src", project, project + ".csproj"))
            .Descendants()
            .Where(e => e.Name.LocalName is "PackageReference" or "ProjectReference" or "FrameworkReference")
            .Select(e =>
                Path.GetFileNameWithoutExtension(
                    e.Attribute("Include")!.Value.Replace('\\', '/') + (e.Name.LocalName == "ProjectReference" ? "" : ".x")
                )
            );
}
