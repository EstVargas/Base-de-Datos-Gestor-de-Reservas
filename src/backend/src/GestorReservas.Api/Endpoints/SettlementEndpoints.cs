using GestorReservas.Api.Infrastructure;
using GestorReservas.Application.Reservations;
using GestorReservas.Application.Settlements;
using GestorReservas.Domain.Common;

namespace GestorReservas.Api.Endpoints;

/// <summary>Cuentas entre aliados: saldos, detalle por reserva y liquidaciones (decisión 2026-12-10).</summary>
public static class SettlementEndpoints
{
    public static void MapSettlementEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/settlements").WithTags("Settlements");
        g.MapGet("/balances", (DateOnly? from, DateOnly? to, Guid? allianceId, SettlementService s, CancellationToken ct) =>
            s.BalancesAsync(from, to, allianceId, ct)).RequirePermission(Permissions.ReportCommissions);
        g.MapGet("/lines", (DateOnly? from, DateOnly? to, Guid? allianceId, string? currency, string? state, SettlementService s, CancellationToken ct) =>
            s.LedgerAsync(from, to, allianceId, currency, state, ct)).RequirePermission(Permissions.ReportCommissions);
        g.MapGet("/", (Guid? allianceId, string? status, SettlementService s, CancellationToken ct) =>
            s.ListAsync(allianceId, status, ct)).RequirePermission(Permissions.ReportCommissions);
        g.MapGet("/{id:guid}", (Guid id, SettlementService s, CancellationToken ct) =>
            s.GetAsync(id, ct)).RequirePermission(Permissions.ReportCommissions);
        g.MapPost("/", async (CreateSettlementRequest r, SettlementService s, CancellationToken ct) =>
        {
            var created = await s.CreateAsync(r, ct);
            return Results.Created($"/api/settlements/{created.SettlementId}", created);
        }).RequirePermission(Permissions.CommissionUpdate);
        g.MapPost("/{id:guid}/accept", (Guid id, SettlementService s, CancellationToken ct) =>
            s.AcceptAsync(id, ct)).RequirePermission(Permissions.CommissionUpdate);
        g.MapPost("/{id:guid}/reject", (Guid id, ReasonRequest r, SettlementService s, CancellationToken ct) =>
            s.RejectAsync(id, r.Reason, ct)).RequirePermission(Permissions.CommissionUpdate);
        g.MapPost("/{id:guid}/paid", (Guid id, SettlementPaidRequest r, SettlementService s, CancellationToken ct) =>
            s.MarkPaidAsync(id, r, ct)).RequirePermission(Permissions.CommissionUpdate);
    }
}
