using System.Text;
using System.Threading.RateLimiting;
using GestorReservas.Api.Infrastructure;
using GestorReservas.Application.Common;
using GestorReservas.Application.Websites;
using GestorReservas.Domain.Common;
using Microsoft.AspNetCore.RateLimiting;

namespace GestorReservas.Api.Endpoints;

/// <summary>Webs conectadas (bloque 12).</summary>
public static class WebsiteEndpoints
{
    private const string RatePolicy = "website-bookings";
    private const int MaxBodyBytes = 256 * 1024;

    /// <summary>120 envíos por minuto por dirección privada y por IP. Las webs reintentan solas si reciben 429.</summary>
    public static void ConfigureRateLimit(RateLimiterOptions o)
    {
        o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        o.AddPolicy(RatePolicy, http => RateLimitPartition.GetFixedWindowLimiter(
            $"{http.Connection.RemoteIpAddress}|{http.Request.RouteValues["key"]}",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = 120, Window = TimeSpan.FromMinutes(1) }));
    }

    public static void MapWebsiteEndpoints(this IEndpointRouteBuilder app)
    {
        // La dirección privada. No usa sesión: la clave de la dirección identifica la web.
        app.MapPost("/api/web/{key}", ReceiveAsync).AllowAnonymous().RequireRateLimiting(RatePolicy).WithTags("Website bookings");

        var g = app.MapGroup("/api").WithTags("Websites");
        g.MapGet("/companies/{companyId:guid}/websites", (Guid companyId, WebsiteService s, CancellationToken ct) =>
            s.ListAsync(companyId, ct)).RequirePermission(Permissions.SettingsIntegrations);
        g.MapPost("/companies/{companyId:guid}/websites", async (Guid companyId, WebsiteRequest r, WebsiteService s, CancellationToken ct) =>
        {
            var w = await s.CreateAsync(companyId, r, ct);
            return Results.Created($"/api/websites/{w.Website.WebsiteConnectionId}", w);
        }).RequirePermission(Permissions.SettingsIntegrations);
        g.MapPut("/websites/{id:guid}", async (Guid id, WebsiteRequest r, WebsiteService s, WebBookingService b, CancellationToken ct) =>
        {
            await s.UpdateAsync(id, r, ct);
            await b.RetryAsync(id, ct);
            return await s.GetAsync(id, ct);
        }).RequirePermission(Permissions.SettingsIntegrations);
        g.MapPost("/websites/{id:guid}/key", (Guid id, WebsiteService s, CancellationToken ct) =>
            s.NewKeyAsync(id, ct)).RequirePermission(Permissions.SettingsIntegrations);
        g.MapDelete("/websites/{id:guid}", async (Guid id, WebsiteService s, CancellationToken ct) =>
        {
            await s.DeleteAsync(id, ct);
            return Results.NoContent();
        }).RequirePermission(Permissions.SettingsIntegrations);
        // Al indicar el tour de un producto se crean las reservas que lo estaban esperando.
        g.MapPut("/websites/{id:guid}/products", async (Guid id, WebsiteProductRequest r, WebsiteService s, WebBookingService b, CancellationToken ct) =>
        {
            await s.SetProductAsync(id, r, ct);
            await b.RetryAsync(id, ct);
            return await s.GetAsync(id, ct);
        }).RequirePermission(Permissions.SettingsIntegrations);
        g.MapDelete("/websites/{id:guid}/products/{productId:guid}", (Guid id, Guid productId, WebsiteService s, CancellationToken ct) =>
            s.RemoveProductAsync(id, productId, ct)).RequirePermission(Permissions.SettingsIntegrations);

        g.MapGet("/companies/{companyId:guid}/web-bookings", (Guid companyId, string? status, int? page, int? pageSize, WebBookingService s, CancellationToken ct) =>
            s.ListAsync(companyId, status, new PageQuery(page ?? 1, pageSize ?? 25), ct)).RequirePermission(Permissions.ReservationCreate);
        g.MapPost("/web-bookings/{id:guid}/create", (Guid id, CompleteWebBookingRequest r, WebBookingService s, CancellationToken ct) =>
            s.CompleteAsync(id, r, ct)).RequirePermission(Permissions.ReservationCreate);
        g.MapPost("/web-bookings/{id:guid}/resolve", async (Guid id, WebBookingService s, CancellationToken ct) =>
        {
            await s.ResolveAsync(id, ct);
            return Results.NoContent();
        }).RequirePermission(Permissions.ReservationCreate);
    }

    private static async Task<IResult> ReceiveAsync(string key, HttpContext http, WebBookingService service, CancellationToken ct)
    {
        var site = await service.FindByKeyAsync(key, ct);
        if (site is null)
            return Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "not_found", detail: "Unknown or paused address.");
        var body = await ReadBodyAsync(http.Request, ct);
        if (body is null)
            return Results.Problem(statusCode: StatusCodes.Status413PayloadTooLarge, title: "too_large", detail: "At most 256 KB.");

        // Desde aquí la petición actúa por la empresa de la web, a nombre de quien la conectó.
        http.User = IntegrationIdentity.For(site.CreatedBy, site.CompanyId, site.BranchId);
        try
        {
            // 200 aunque quede para revisar: ya está guardada y la web no debe reintentar.
            return Results.Ok(new { bookings = await service.ReceiveAsync(site, body, http.Request.ContentType, ct) });
        }
        catch (WebBookingTakenException)
        {
            return Results.Problem(statusCode: StatusCodes.Status409Conflict, title: "already_receiving", detail: "This booking is already being received. Try again.");
        }
    }

    private static async Task<string?> ReadBodyAsync(HttpRequest request, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int read;
        while ((read = await request.Body.ReadAsync(chunk, ct)) > 0)
        {
            if (buffer.Length + read > MaxBodyBytes) return null;
            buffer.Write(chunk, 0, read);
        }
        return Encoding.UTF8.GetString(buffer.ToArray());
    }
}
