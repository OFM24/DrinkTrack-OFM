using System.Text.Json.Nodes;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace DrinkTrack.Api;

/// <summary>El contrato de la API en OpenAPI. De él salen los tipos del panel (web/src/api.gen.ts).</summary>
public static class Contract
{
    public static IServiceCollection AddContract(this IServiceCollection services) =>
        services.AddOpenApi(o =>
        {
            o.AddDocumentTransformer(
                (document, _, _) =>
                {
                    document.Servers?.Clear(); // Depende de dónde se ejecute.
                    // Que un dato pueda faltar lo dice quien lo usa, no la enumeración: si no, el nulo se cuela en todas partes.
                    foreach (var schema in document.Components?.Schemas?.Values ?? [])
                        WithoutNulls(schema.Enum);
                    return Task.CompletedTask;
                }
            );
            o.AddSchemaTransformer(
                (schema, context, _) =>
                {
                    var type = Nullable.GetUnderlyingType(context.JsonTypeInfo.Type) ?? context.JsonTypeInfo.Type;
                    // Los números también se admiten como texto, pero siempre se envían como números.
                    if (schema.Type is { } kind && (kind & (JsonSchemaType.Integer | JsonSchemaType.Number)) != 0)
                        (schema.Type, schema.Pattern) = (kind & ~JsonSchemaType.String, null);
                    // El generador no sabe qué escribe un conversor propio.
                    if (type == typeof(DateTime))
                    {
                        var nullable = type != context.JsonTypeInfo.Type;
                        schema.Type = nullable ? JsonSchemaType.String | JsonSchemaType.Null : JsonSchemaType.String;
                        schema.Format = "date-time";
                    }
                    return Task.CompletedTask;
                }
            );
        });

    private static void WithoutNulls(IList<JsonNode>? values)
    {
        for (var i = (values?.Count ?? 0) - 1; i >= 0; i--)
            if (values![i] is null)
                values.RemoveAt(i);
    }
}
