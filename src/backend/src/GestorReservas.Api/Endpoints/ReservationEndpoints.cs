using GestorReservas.Api.Infrastructure;
using GestorReservas.Application.Common;
using GestorReservas.Application.Reservations;
using GestorReservas.Domain.Common;
using Microsoft.AspNetCore.Mvc;

namespace GestorReservas.Api.Endpoints;

public static class ReservationEndpoints
{
    public static void MapReservationEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/reservations").WithTags("Reservations");
        g.MapGet("/", (DateOnly? from, DateOnly? to, string? status, Guid? tourId, int? page, int? pageSize, ReservationService s, CancellationToken ct) =>
            s.ListAsync(from, to, status, tourId, new PageQuery(page ?? 1, pageSize ?? 50), ct)).RequirePermission(Permissions.ReservationView);
        g.MapGet("/booking-parties", (DateOnly tourDate, ReservationService s, CancellationToken ct) =>
            s.BookingPartiesAsync(tourDate, ct)).RequirePermission(Permissions.ReservationCreate);
        g.MapGet("/terms", (Guid tourScheduleId, DateOnly tourDate, Guid? branchId, ReservationService s, CancellationToken ct) =>
            s.TermsAsync(tourScheduleId, tourDate, branchId, ct)).RequirePermission(Permissions.ReservationCreate);
        g.MapGet("/{id:guid}", (Guid id, ReservationService s, CancellationToken ct) =>
            s.GetAsync(id, ct)).RequirePermission(Permissions.ReservationView);
        g.MapPost("/", async (CreateReservationRequest r, ReservationService s, CancellationToken ct) =>
        {
            var res = await s.CreateAsync(r, ct);
            return Results.Created($"/api/reservations/{res.ReservationId}", res);
        }).RequirePermission(Permissions.ReservationCreate);
        g.MapPut("/{id:guid}", (Guid id, UpdateReservationRequest r, ReservationService s, CancellationToken ct) =>
            s.UpdateAsync(id, r, ct)).RequirePermission(Permissions.ReservationUpdate);

        // El cuerpo es opcional: { "pickupTime": "07:15" } cuando hay que recoger al cliente.
        g.MapPost("/{id:guid}/confirm", (Guid id, [FromBody] ConfirmRequest? r, ReservationService s, CancellationToken ct) =>
            s.ConfirmAsync(id, r, ct)).RequirePermission(Permissions.ReservationConfirm);
        g.MapPost("/{id:guid}/pickup-time", (Guid id, PickupTimeRequest r, ReservationService s, CancellationToken ct) =>
            s.SetPickupTimeAsync(id, r, ct)).RequirePermission(Permissions.ReservationConfirm);
        g.MapPost("/{id:guid}/reject", (Guid id, ReasonRequest r, ReservationService s, CancellationToken ct) =>
            s.RejectAsync(id, r, ct)).RequirePermission(Permissions.ReservationReject);
        g.MapPost("/{id:guid}/cancel", (Guid id, ReasonRequest r, ReservationService s, CancellationToken ct) =>
            s.CancelAsync(id, r, ct)).RequirePermission(Permissions.ReservationCancel);
        g.MapPost("/{id:guid}/complete", (Guid id, ReservationService s, CancellationToken ct) =>
            s.CompleteAsync(id, ct)).RequirePermission(Permissions.ReservationComplete);
        g.MapPost("/{id:guid}/no-show", (Guid id, ReasonRequest r, ReservationService s, CancellationToken ct) =>
            s.NoShowAsync(id, r, ct)).RequirePermission(Permissions.ReservationNoshow);
        g.MapPost("/{id:guid}/charge", (Guid id, ChargeRequest r, ReservationService s, CancellationToken ct) =>
            s.AdjustChargeAsync(id, r, ct)).RequirePermission(Permissions.CommissionUpdate);
    }
}
