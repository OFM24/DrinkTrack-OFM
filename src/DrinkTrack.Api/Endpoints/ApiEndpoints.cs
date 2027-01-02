using System.Security.Claims;
using DrinkTrack.Api.Security;
using DrinkTrack.Application;
using DrinkTrack.Application.Ports;
using DrinkTrack.Domain.Common;
using DrinkTrack.Domain.Consumptions;
using DrinkTrack.Domain.Drinks;
using DrinkTrack.Domain.Groups;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.AspNetCore.Server.Kestrel.Core.Features;

namespace DrinkTrack.Api.Endpoints;

public static class ApiEndpoints
{
    public static void MapApi(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api").RequireAuthorization(AccessSessions.Scheme);
        // Un formulario de otro sitio no puede enviar cabeceras propias: evita CSRF con la cookie de sesión.
        api.AddEndpointFilter(
            async (context, next) =>
                HttpMethods.IsGet(context.HttpContext.Request.Method) || context.HttpContext.Request.Headers.ContainsKey("X-Requested-With")
                    ? await next(context)
                    : Results.Problem("Falta la cabecera X-Requested-With.", statusCode: StatusCodes.Status400BadRequest)
        );

        api.MapGet("/sesion", async (ClaimsPrincipal me, Profiles use, IPhotoStorage photos, CancellationToken ct) =>
        {
            var who = await use.WhoAsync(me.Me(), ct);
            return new SessionView(who.Id, who.Alias, me.Me().IsAdmin, photos.IsAvailable);
        });
        api.MapDelete("/sesion", async (HttpContext http, AccessSessions sessions) =>
        {
            await sessions.CloseAsync(http);
            return Results.NoContent();
        });

        api.MapGet("/inicio", (ClaimsPrincipal me, Home use, CancellationToken ct) => use.GetAsync(me.Me(), ct));
        api.MapGet("/actividad", (Guid? grupo, Guid? evento, DateTimeOffset? antes, ClaimsPrincipal me, Feed use, CancellationToken ct) =>
            use.LatestAsync(me.Me(), grupo, evento, antes?.UtcDateTime, ct)
        );
        api.MapGet(
            "/ranking",
            (
                TimePeriod? periodo,
                Guid? grupo,
                Guid? evento,
                DrinkCategory? categoria,
                ClaimsPrincipal me,
                Rankings use,
                CancellationToken ct
            ) => use.GetAsync(me.Me(), periodo ?? TimePeriod.Month, grupo, evento, categoria, ct)
        );
        api.MapGet("/personas", (Profiles use, CancellationToken ct) => use.PeopleAsync(ct));

        MapProfile(api);
        MapConsumptions(api.MapGroup("/consumiciones"));
        MapRounds(api.MapGroup("/rondas"));
        MapDrinks(api.MapGroup("/bebidas"));
        MapVenues(api.MapGroup("/locales"));
        MapGroups(api.MapGroup("/grupos"));
        MapEvents(api.MapGroup("/eventos"));
    }

    private static void MapProfile(RouteGroupBuilder g)
    {
        g.MapGet("/perfil", (ClaimsPrincipal me, Profiles use, CancellationToken ct) => use.GetAsync(me.Me(), ct));
        g.MapPut("/perfil", async (ProfileData data, ClaimsPrincipal me, Profiles use, CancellationToken ct) =>
        {
            await use.UpdateAsync(me.Me(), data, ct);
            return Results.NoContent();
        });
        g.MapGet("/noches", (ClaimsPrincipal me, Insights use, CancellationToken ct) => use.NightsAsync(me.Me(), ct));
        g.MapGet("/noches/{fecha}", (DateOnly fecha, ClaimsPrincipal me, Insights use, CancellationToken ct) =>
            use.RouteAsync(me.Me(), fecha, ct)
        );
        g.MapGet("/cara-a-cara/{id:guid}", (Guid id, ClaimsPrincipal me, Insights use, CancellationToken ct) =>
            use.CompareAsync(me.Me(), id, ct)
        );
        g.MapGet("/resumen", (int anio, int? mes, ClaimsPrincipal me, Insights use, CancellationToken ct) =>
            use.WrappedAsync(me.Me(), anio, mes, ct)
        );
    }

    private static void MapConsumptions(RouteGroupBuilder g)
    {
        g.MapPost("/", (ConsumptionData data, ClaimsPrincipal me, ConsumptionLog use, CancellationToken ct) =>
            use.RecordAsync(me.Me(), data, ct)
        );
        g.MapPost("/{id:guid}/yo-tambien", (Guid id, MeTooRequest data, ClaimsPrincipal me, ConsumptionLog use, CancellationToken ct) =>
            use.MeTooAsync(me.Me(), id, data.Confirmed, ct)
        );
        g.MapPut("/{id:guid}", (Guid id, CorrectionData data, ClaimsPrincipal me, ConsumptionLog use, CancellationToken ct) =>
            use.CorrectAsync(me.Me(), id, data, ct)
        );
        g.MapDelete("/{id:guid}", async (Guid id, ClaimsPrincipal me, ConsumptionLog use, CancellationToken ct) =>
        {
            await use.DeleteAsync(me.Me(), id, ct);
            return Results.NoContent();
        });
        g.MapPut("/{id:guid}/reaccion", (Guid id, ReactionRequest data, ClaimsPrincipal me, ConsumptionLog use, CancellationToken ct) =>
            use.ReactAsync(me.Me(), id, data.Type, ct)
        );
        g.MapPut("/{id:guid}/foto", AddPhotoAsync);
        g.MapDelete("/{id:guid}/foto", (Guid id, ClaimsPrincipal me, Photos use, CancellationToken ct) => use.RemoveAsync(me.Me(), id, ct));
        MapPhoto(g, "miniatura", PhotoSize.Thumbnail);
        MapPhoto(g, "vista", PhotoSize.Preview);
    }

    /// <summary>El cuerpo es la foto, tal cual. Se envía a su almacén según llega, sin guardarla aquí.</summary>
    private static Task<ConsumptionView> AddPhotoAsync(Guid id, HttpContext http, ClaimsPrincipal me, Photos use, CancellationToken ct)
    {
        if (http.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } size)
            size.MaxRequestBodySize = Math.Max(Photos.MaxBytes, http.Request.ContentLength ?? 0); // Si se pasa, lo dice el caso de uso.
        // Con mala cobertura llega a trompicones.
        if (http.Features.Get<IHttpMinRequestBodyDataRateFeature>() is { } rate)
            rate.MinDataRate = new MinDataRate(100, TimeSpan.FromSeconds(30));
        return use.AddAsync(me.Me(), id, http.Request.Body, http.Request.ContentLength, ct);
    }

    private static void MapPhoto(RouteGroupBuilder g, string path, PhotoSize size) =>
        g.MapGet(
                $"/{{id:guid}}/foto/{{foto:guid}}/{path}",
                async (Guid id, Guid foto, HttpContext http, Photos use, CancellationToken ct) =>
                {
                    var photo = await use.OpenAsync(id, foto, size, ct);
                    http.Response.Headers.CacheControl = "private, max-age=31536000, immutable"; // Otra foto tiene otra dirección.
                    return Results.Stream(photo.Content, photo.Mime);
                }
            )
            .ExcludeFromDescription();

    private static void MapRounds(RouteGroupBuilder g)
    {
        g.MapPost("/", (RoundData data, ClaimsPrincipal me, Rounds use, CancellationToken ct) => use.InviteAsync(me.Me(), data, ct));
        g.MapDelete("/{id:guid}", async (Guid id, ClaimsPrincipal me, Rounds use, CancellationToken ct) =>
        {
            await use.CancelAsync(me.Me(), id, ct);
            return Results.NoContent();
        });
        g.MapGet("/balance", (Guid? grupo, Guid? evento, ClaimsPrincipal me, Groups use, CancellationToken ct) =>
            use.BalanceAsync(me.Me(), grupo, evento, ct)
        );
    }

    private static void MapDrinks(RouteGroupBuilder g)
    {
        g.MapGet("/", (bool? archivadas, DrinkCatalog use, CancellationToken ct) => use.ListAsync(archivadas == true, ct));
        g.MapPost("/", (DrinkData data, ClaimsPrincipal me, DrinkCatalog use, CancellationToken ct) => use.CreateAsync(me.Me(), data, ct));
        g.MapPut("/{id:guid}", (Guid id, DrinkEdit data, ClaimsPrincipal me, DrinkCatalog use, CancellationToken ct) =>
            use.EditAsync(me.Me(), id, data, ct)
        );
        g.MapPut("/{id:guid}/archivada", (Guid id, ArchiveRequest data, ClaimsPrincipal me, DrinkCatalog use, CancellationToken ct) =>
            use.ArchiveAsync(me.Me(), id, data.Archived, ct)
        );
        g.MapPost("/{id:guid}/formatos", (Guid id, FormatData data, ClaimsPrincipal me, DrinkCatalog use, CancellationToken ct) =>
            use.AddFormatAsync(me.Me(), id, data, ct)
        );
        g.MapPut(
            "/{id:guid}/formatos/{formato:guid}",
            (Guid id, Guid formato, FormatData data, ClaimsPrincipal me, DrinkCatalog use, CancellationToken ct) =>
                use.EditFormatAsync(me.Me(), id, formato, data, ct)
        );
        g.MapPut(
            "/{id:guid}/formatos/{formato:guid}/archivado",
            (Guid id, Guid formato, ArchiveRequest data, ClaimsPrincipal me, DrinkCatalog use, CancellationToken ct) =>
                use.ArchiveFormatAsync(me.Me(), id, formato, data.Archived, ct)
        );
    }

    private static void MapVenues(RouteGroupBuilder g)
    {
        g.MapGet("/", (ClaimsPrincipal me, VenueDirectory use, CancellationToken ct) => use.ListAsync(me.Me(), ct));
        g.MapPost("/", (VenueData data, ClaimsPrincipal me, VenueDirectory use, CancellationToken ct) =>
            use.CreateAsync(me.Me(), data, ct)
        );
        g.MapGet("/{id:guid}", (Guid id, ClaimsPrincipal me, VenueDirectory use, CancellationToken ct) => use.GetAsync(me.Me(), id, ct));
        g.MapPut("/{id:guid}", async (Guid id, VenueData data, ClaimsPrincipal me, VenueDirectory use, CancellationToken ct) =>
        {
            await use.EditAsync(me.Me(), id, data, ct);
            return Results.NoContent();
        });
        g.MapPut(
            "/{id:guid}/archivado",
            async (Guid id, ArchiveRequest data, ClaimsPrincipal me, VenueDirectory use, CancellationToken ct) =>
            {
                await use.ArchiveAsync(me.Me(), id, data.Archived, ct);
                return Results.NoContent();
            }
        );
    }

    private static void MapGroups(RouteGroupBuilder g)
    {
        g.MapGet("/", (ClaimsPrincipal me, Groups use, CancellationToken ct) => use.ListAsync(me.Me(), ct));
        g.MapPost("/", (GroupData data, ClaimsPrincipal me, Groups use, CancellationToken ct) => use.CreateAsync(me.Me(), data, ct));
        g.MapPost("/entrar", (JoinRequest data, ClaimsPrincipal me, Groups use, CancellationToken ct) =>
            use.JoinAsync(me.Me(), data.Code, ct)
        );
        g.MapGet("/{id:guid}", (Guid id, ClaimsPrincipal me, Groups use, CancellationToken ct) => use.GetAsync(me.Me(), id, ct));
        g.MapPut("/{id:guid}", (Guid id, GroupData data, ClaimsPrincipal me, Groups use, CancellationToken ct) =>
            use.EditAsync(me.Me(), id, data, ct)
        );
        g.MapPost("/{id:guid}/codigo", (Guid id, ClaimsPrincipal me, Groups use, CancellationToken ct) =>
            use.RenewCodeAsync(me.Me(), id, ct)
        );
        g.MapPut(
            "/{id:guid}/miembros/{persona:guid}",
            (Guid id, Guid persona, RoleRequest data, ClaimsPrincipal me, Groups use, CancellationToken ct) =>
                use.ChangeRoleAsync(me.Me(), id, persona, data.Role, ct)
        );
        g.MapDelete(
            "/{id:guid}/miembros/{persona:guid}",
            async (Guid id, Guid persona, ClaimsPrincipal me, Groups use, CancellationToken ct) =>
            {
                await use.RemoveAsync(me.Me(), id, persona, ct);
                return Results.NoContent();
            }
        );
    }

    private static void MapEvents(RouteGroupBuilder g)
    {
        g.MapGet("/", (ClaimsPrincipal me, Events use, CancellationToken ct) => use.ListAsync(me.Me(), ct));
        g.MapPost("/", (EventData data, ClaimsPrincipal me, Events use, CancellationToken ct) => use.CreateAsync(me.Me(), data, ct));
        g.MapGet("/{id:guid}", (Guid id, ClaimsPrincipal me, Events use, CancellationToken ct) => use.GetAsync(me.Me(), id, ct));
        g.MapPut("/{id:guid}", (Guid id, EventData data, ClaimsPrincipal me, Events use, CancellationToken ct) =>
            use.EditAsync(me.Me(), id, data, ct)
        );
        g.MapPost("/{id:guid}/apuntarse", (Guid id, ClaimsPrincipal me, Events use, CancellationToken ct) =>
            use.JoinAsync(me.Me(), id, ct)
        );
        g.MapPost("/{id:guid}/salir", (Guid id, ClaimsPrincipal me, Events use, CancellationToken ct) => use.LeaveAsync(me.Me(), id, ct));
        g.MapPost("/{id:guid}/cerrar", (Guid id, ClaimsPrincipal me, Events use, CancellationToken ct) => use.CloseAsync(me.Me(), id, ct));
    }

    private sealed record SessionView(Guid Id, string Alias, bool IsAdmin, bool HasPhotos);

    private sealed record MeTooRequest(bool Confirmed = false);

    private sealed record ReactionRequest(ReactionType? Type = null);

    private sealed record ArchiveRequest(bool Archived);

    private sealed record JoinRequest(string Code);

    private sealed record RoleRequest(GroupRole Role);
}
