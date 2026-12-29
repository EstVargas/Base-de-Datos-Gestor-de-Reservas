using GestorReservas.Api.Infrastructure;
using GestorReservas.Application.Reports;
using GestorReservas.Domain.Common;

namespace GestorReservas.Api.Endpoints;

public static class ReportEndpoints
{
    public static void MapReportEndpoints(this IEndpointRouteBuilder app)
    {
        // reservation.view: el rol Operador lo tiene, y el reporte solo resume reservas que ya puede abrir una por una.
        app.MapGet("/api/reports/daily-operations", (DateOnly date, Guid? operatorCompanyId, DailyOperationsService s, CancellationToken ct) =>
            s.GetAsync(date, operatorCompanyId, ct)).RequirePermission(Permissions.ReservationView).WithTags("Reports");
    }
}
