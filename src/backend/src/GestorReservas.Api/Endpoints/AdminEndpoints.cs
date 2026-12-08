using GestorReservas.Api.Infrastructure;
using GestorReservas.Application.Admin;
using GestorReservas.Application.Common;
using GestorReservas.Domain.Common;

namespace GestorReservas.Api.Endpoints;

public static class AdminEndpoints
{
    public static void MapAdminEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/catalogs", (AdminService s, CancellationToken ct) => s.CatalogsAsync(ct))
            .RequirePermission(Permissions.RoleView).WithTags("Admin");
        app.MapGet("/api/audit", (string? entity, DateOnly? from, DateOnly? to, int? page, int? pageSize, AdminService s, CancellationToken ct) =>
            s.AuditAsync(entity, from, to, new PageQuery(page ?? 1, pageSize ?? 50), ct))
            .RequirePermission(Permissions.AuditView).WithTags("Admin");
        app.MapGet("/api/billing", (int? year, AdminService s, CancellationToken ct) =>
            s.BillingAsync(year ?? DateTime.UtcNow.Year, ct))
            .RequirePermission(Permissions.ReportSales).WithTags("Admin");
    }
}
