using GestorReservas.Api.Infrastructure;
using GestorReservas.Application.Abstractions;
using GestorReservas.Domain.Common;
using Microsoft.EntityFrameworkCore;

namespace GestorReservas.Api.Endpoints;

public sealed record CompanySummary(Guid CompanyId, string Code, string CommercialName, string Type, string Status);

/// <summary>Lectura de empresas. Paso 1 solo expone la lista, para probar permisos y aislamiento por empresa; el resto llega en el paso 2.</summary>
public static class CompanyEndpoints
{
    public static void MapCompanyEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/companies").WithTags("Companies");

        group.MapGet("/", async (IAppDbContext db, CancellationToken ct) =>
            await db.Companies
                .OrderBy(c => c.CommercialName)
                .Select(c => new CompanySummary(c.CompanyId, c.Code, c.CommercialName, c.CompanyType!.Code, c.CompanyStatus!.Code))
                .ToListAsync(ct))
            .RequirePermission(Permissions.CompanyView);

        group.MapGet("/{id:guid}", async (Guid id, IAppDbContext db, CancellationToken ct) =>
            await db.Companies
                .Where(c => c.CompanyId == id)
                .Select(c => new CompanySummary(c.CompanyId, c.Code, c.CommercialName, c.CompanyType!.Code, c.CompanyStatus!.Code))
                .FirstOrDefaultAsync(ct) is { } company
                ? Results.Ok(company)
                : Results.NotFound())
            .RequirePermission(Permissions.CompanyView);
    }
}
