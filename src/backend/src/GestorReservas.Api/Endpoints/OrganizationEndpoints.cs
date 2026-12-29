using GestorReservas.Api.Infrastructure;
using GestorReservas.Application.Alliances;
using GestorReservas.Application.Common;
using GestorReservas.Application.Companies;
using GestorReservas.Domain.Common;

namespace GestorReservas.Api.Endpoints;

public static class OrganizationEndpoints
{
    public static void MapOrganizationEndpoints(this IEndpointRouteBuilder app)
    {
        var companies = app.MapGroup("/api/companies").WithTags("Companies");
        companies.MapGet("/", (string? type, string? search, int? page, int? pageSize, CompanyService s, CancellationToken ct) =>
            s.ListAsync(type, search, new PageQuery(page ?? 1, pageSize ?? 50), ct)).RequirePermission(Permissions.CompanyView);
        companies.MapGet("/directory", (string type, CompanyService s, CancellationToken ct) =>
            s.DirectoryAsync(type, ct)).RequirePermission(Permissions.CompanyUpdate);
        companies.MapGet("/{id:guid}", (Guid id, CompanyService s, CancellationToken ct) =>
            s.GetAsync(id, ct)).RequirePermission(Permissions.CompanyView);
        companies.MapPost("/", async (CompanyRequest r, CompanyService s, CancellationToken ct) =>
        {
            var c = await s.CreateAsync(r, ct);
            return Results.Created($"/api/companies/{c.CompanyId}", c);
        }).RequirePermission(Permissions.CompanyCreate);
        companies.MapPut("/{id:guid}", (Guid id, CompanyRequest r, CompanyService s, CancellationToken ct) =>
            s.UpdateAsync(id, r, ct)).RequirePermission(Permissions.CompanyUpdate);
        companies.MapPost("/{id:guid}/status", (Guid id, StatusRequest r, CompanyService s, CancellationToken ct) =>
            s.SetStatusAsync(id, r, ct)).RequirePermission(Permissions.CompanyDisable);

        companies.MapGet("/{id:guid}/branches", (Guid id, CompanyService s, CancellationToken ct) =>
            s.ListBranchesAsync(id, ct)).RequirePermission(Permissions.CompanyView).WithTags("Branches");
        companies.MapPost("/{id:guid}/branches", async (Guid id, BranchRequest r, CompanyService s, CancellationToken ct) =>
        {
            var b = await s.CreateBranchAsync(id, r, ct);
            return Results.Created($"/api/branches/{b.BranchId}", b);
        }).RequirePermission(Permissions.CompanyUpdate).WithTags("Branches");

        var branches = app.MapGroup("/api/branches").WithTags("Branches");
        branches.MapGet("/{id:guid}", (Guid id, CompanyService s, CancellationToken ct) =>
            s.GetBranchAsync(id, ct)).RequireAuthorization();
        branches.MapPut("/{id:guid}", (Guid id, BranchRequest r, CompanyService s, CancellationToken ct) =>
            s.UpdateBranchAsync(id, r, ct)).RequirePermission(Permissions.CompanyUpdate);
        branches.MapPost("/{id:guid}/status", (Guid id, StatusRequest r, CompanyService s, CancellationToken ct) =>
            s.SetBranchStatusAsync(id, r, ct)).RequirePermission(Permissions.CompanyUpdate);
        branches.MapDelete("/{id:guid}", async (Guid id, CompanyService s, CancellationToken ct) =>
        {
            await s.DeleteBranchAsync(id, ct);
            return Results.NoContent();
        }).RequirePermission(Permissions.CompanyUpdate);

        // Alianzas: no hay permisos propios en el catálogo (spec 3.2); las gestiona quien administra la empresa operadora.
        var alliances = app.MapGroup("/api/alliances").WithTags("Alliances");
        alliances.MapGet("/", (string? status, AllianceService s, CancellationToken ct) =>
            s.ListAsync(status, ct)).RequirePermission(Permissions.CompanyView);
        alliances.MapGet("/{id:guid}", (Guid id, AllianceService s, CancellationToken ct) =>
            s.GetAsync(id, ct)).RequirePermission(Permissions.CompanyView);
        alliances.MapPost("/", async (AllianceRequest r, AllianceService s, CancellationToken ct) =>
        {
            var a = await s.CreateAsync(r, ct);
            return Results.Created($"/api/alliances/{a.AllianceId}", a);
        }).RequirePermission(Permissions.CompanyUpdate);
        alliances.MapPut("/{id:guid}", (Guid id, AllianceRequest r, AllianceService s, CancellationToken ct) =>
            s.UpdateAsync(id, r, ct)).RequirePermission(Permissions.CompanyUpdate);
        alliances.MapPut("/{id:guid}/tour-commissions", (Guid id, IReadOnlyList<TourCommissionDto> r, AllianceService s, CancellationToken ct) =>
            s.SetTourCommissionsAsync(id, r, ct)).RequirePermission(Permissions.CompanyUpdate);
        alliances.MapPost("/{id:guid}/status", (Guid id, StatusRequest r, AllianceService s, CancellationToken ct) =>
            s.SetStatusAsync(id, r, ct)).RequirePermission(Permissions.CompanyUpdate);
        alliances.MapGet("/changes", (int? days, AllianceService s, CancellationToken ct) =>
            s.ChangesAsync(days ?? 30, ct)).RequirePermission(Permissions.CompanyView);
        alliances.MapPost("/{id:guid}/accept", (Guid id, AcceptAllianceRequest r, AllianceService s, CancellationToken ct) =>
            s.AcceptAsync(id, r, ct)).RequirePermission(Permissions.CompanyUpdate);
        alliances.MapPost("/{id:guid}/reject", (Guid id, AllianceService s, CancellationToken ct) =>
            s.RejectAsync(id, ct)).RequirePermission(Permissions.CompanyUpdate);
        alliances.MapDelete("/{id:guid}", async (Guid id, AllianceService s, CancellationToken ct) =>
        {
            await s.WithdrawAsync(id, ct);
            return Results.NoContent();
        }).RequirePermission(Permissions.CompanyUpdate);
    }
}
