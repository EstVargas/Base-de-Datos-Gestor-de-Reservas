using GestorReservas.Api.Infrastructure;
using GestorReservas.Application.Common;
using GestorReservas.Application.Tours;
using GestorReservas.Domain.Common;

namespace GestorReservas.Api.Endpoints;

public static class TourEndpoints
{
    public static void MapTourEndpoints(this IEndpointRouteBuilder app)
    {
        var tours = app.MapGroup("/api/tours").WithTags("Tours");
        tours.MapGet("/", (string? search, Guid? operatorCompanyId, int? page, int? pageSize, TourService s, CancellationToken ct) =>
            s.ListAsync(search, operatorCompanyId, new PageQuery(page ?? 1, pageSize ?? 50), ct)).RequirePermission(Permissions.TourView);
        tours.MapGet("/{id:guid}", (Guid id, TourService s, CancellationToken ct) =>
            s.GetAsync(id, ct)).RequirePermission(Permissions.TourView);
        tours.MapPost("/", async (TourRequest r, TourService s, CancellationToken ct) =>
        {
            var t = await s.CreateAsync(r, ct);
            return Results.Created($"/api/tours/{t.TourId}", t);
        }).RequirePermission(Permissions.TourCreate);
        tours.MapPut("/{id:guid}", (Guid id, TourRequest r, TourService s, CancellationToken ct) =>
            s.UpdateAsync(id, r, ct)).RequirePermission(Permissions.TourUpdate);
        tours.MapPut("/{id:guid}/cancellation-policy", (Guid id, CancellationPolicyDto r, TourService s, CancellationToken ct) =>
            s.SetCancellationPolicyAsync(id, r, ct)).RequirePermission(Permissions.TourUpdate);
        // El permiso exacto depende del estado pedido: lo revisa el servicio.
        tours.MapPost("/{id:guid}/status", (Guid id, StatusRequest r, TourService s, CancellationToken ct) =>
            s.SetStatusAsync(id, r, ct)).RequireAuthorization();
        tours.MapDelete("/{id:guid}", async (Guid id, TourService s, CancellationToken ct) =>
        {
            await s.DeleteAsync(id, ct);
            return Results.NoContent();
        }).RequirePermission(Permissions.TourDelete);

        // Bloque 10: la lista de lo que pueden incluir los tours de una operadora. Solo el administrador la cambia.
        var items = app.MapGroup("/api").WithTags("Inclusions");
        items.MapGet("/companies/{companyId:guid}/inclusions", (Guid companyId, InclusionService s, CancellationToken ct) =>
            s.ListAsync(companyId, ct)).RequirePermission(Permissions.TourView);
        items.MapPost("/companies/{companyId:guid}/inclusions", async (Guid companyId, InclusionItemRequest r, InclusionService s, CancellationToken ct) =>
        {
            var item = await s.CreateAsync(companyId, r, ct);
            return Results.Created($"/api/inclusions/{item.InclusionItemId}", item);
        }).RequirePermission(Permissions.TourIncludes);
        items.MapPut("/inclusions/{id:guid}", (Guid id, InclusionItemRequest r, InclusionService s, CancellationToken ct) =>
            s.RenameAsync(id, r, ct)).RequirePermission(Permissions.TourIncludes);
        items.MapDelete("/inclusions/{id:guid}", async (Guid id, InclusionService s, CancellationToken ct) =>
        {
            await s.DeleteAsync(id, ct);
            return Results.NoContent();
        }).RequirePermission(Permissions.TourIncludes);

        tours.MapGet("/{id:guid}/availability", (Guid id, DateOnly from, DateOnly to, TourService s, CancellationToken ct) =>
            s.AvailabilityAsync(id, from, to, ct)).RequirePermission(Permissions.TourView).WithTags("Availability");

        tours.MapPost("/{id:guid}/schedules", async (Guid id, ScheduleRequest r, TourService s, CancellationToken ct) =>
        {
            var sc = await s.AddScheduleAsync(id, r, ct);
            return Results.Created($"/api/schedules/{sc.TourScheduleId}", sc);
        }).RequirePermission(Permissions.ScheduleCreate).WithTags("Schedules");

        var schedules = app.MapGroup("/api/schedules").WithTags("Schedules");
        schedules.MapGet("/{id:guid}", (Guid id, TourService s, CancellationToken ct) =>
            s.GetScheduleAsync(id, ct)).RequirePermission(Permissions.ScheduleView);
        schedules.MapPut("/{id:guid}", (Guid id, ScheduleRequest r, TourService s, CancellationToken ct) =>
            s.UpdateScheduleAsync(id, r, ct)).RequirePermission(Permissions.ScheduleUpdate);
        schedules.MapPost("/{id:guid}/status", (Guid id, StatusRequest r, TourService s, CancellationToken ct) =>
            s.SetScheduleStatusAsync(id, r, ct)).RequireAuthorization();
        schedules.MapDelete("/{id:guid}", async (Guid id, TourService s, CancellationToken ct) =>
        {
            await s.DeleteScheduleAsync(id, ct);
            return Results.NoContent();
        }).RequirePermission(Permissions.ScheduleDelete);
        schedules.MapGet("/{id:guid}/price-history", (Guid id, TourService s, CancellationToken ct) =>
            s.PriceHistoryAsync(id, ct)).RequirePermission(Permissions.ScheduleView);

        schedules.MapGet("/{id:guid}/exceptions", (Guid id, DateOnly? from, TourService s, CancellationToken ct) =>
            s.ListExceptionsAsync(id, from, ct)).RequirePermission(Permissions.ScheduleView);
        schedules.MapPost("/{id:guid}/exceptions", (Guid id, CalendarExceptionRequest r, TourService s, CancellationToken ct) =>
            s.AddExceptionAsync(id, r, ct)).RequirePermission(Permissions.ScheduleUpdate);
        schedules.MapDelete("/{id:guid}/exceptions/{exceptionId:guid}", async (Guid id, Guid exceptionId, TourService s, CancellationToken ct) =>
        {
            await s.RemoveExceptionAsync(id, exceptionId, ct);
            return Results.NoContent();
        }).RequirePermission(Permissions.ScheduleUpdate);
    }
}
