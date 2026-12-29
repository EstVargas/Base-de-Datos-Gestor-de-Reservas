using GestorReservas.Application.Abstractions;
using GestorReservas.Application.Common;
using GestorReservas.Domain.Common;
using Microsoft.EntityFrameworkCore;

namespace GestorReservas.Application.Admin;

public sealed record RoleDto(string Code, string Name, string? Description, IReadOnlyList<string> Permissions);
public sealed record PermissionDto(string Code, string Module, string Name, string? Description);
/// <summary>Una fila del reporte de facturación: una empresa en un mes.</summary>
public sealed record BillingRowDto(
    string Month, Guid CompanyId, string CompanyName, string CompanyType, int ConfirmedReservations, int Participants);

public sealed record CatalogsDto(IReadOnlyList<RoleDto> Roles, IReadOnlyList<PermissionDto> Permissions);

public sealed record AuditEntryDto(
    Guid AuditLogId, DateTime OccurredAt, Guid? UserId, string? UserEmail, Guid? CompanyId,
    string Action, string EntityName, string RecordId, string? PreviousValues, string? NewValues, string? IpAddress);

/// <summary>Consultas de solo lectura para administración: catálogos de roles y permisos, y la bitácora.</summary>
public sealed class AdminService(IAppDbContext db, ICurrentUser user)
{
    public async Task<CatalogsDto> CatalogsAsync(CancellationToken ct)
    {
        var roles = await db.Roles.Where(r => r.IsActive).OrderBy(r => r.DisplayOrder)
            .Select(r => new RoleDto(r.Code, r.Name, r.Description,
                r.RolePermissions.Select(rp => rp.Permission!.Code).OrderBy(c => c).ToList()))
            .ToListAsync(ct);
        var permissions = await db.Permissions.Where(p => p.IsActive)
            .OrderBy(p => p.Module).ThenBy(p => p.DisplayOrder)
            .Select(p => new PermissionDto(p.Code, p.Module, p.Name, p.Description))
            .ToListAsync(ct);
        return new(roles, permissions);
    }

    /// <summary>
    /// Reservas confirmadas por empresa y por mes, para cobrar la mensualidad (solo Super Admin). Cuenta las
    /// reservas CONFIRMED, COMPLETED y NO_SHOW (todas pasaron por confirmadas) según la fecha del tour. Cada reserva
    /// suma a la operadora y a la reservante de su alianza; una directa, solo a la operadora.
    /// </summary>
    public async Task<IReadOnlyList<BillingRowDto>> BillingAsync(int year, CancellationToken ct)
    {
        if (!user.IsSuperAdmin)
            throw new ForbiddenException("Only the Super Admin can see billing.");
        var from = new DateOnly(year, 1, 1);
        var to = from.AddYears(1);
        string[] counted = [Codes.Reservation.Confirmed, Codes.Reservation.Completed, Codes.Reservation.NoShow];

        var rows = await db.Reservations.AsNoTracking()
            .Where(r => r.TourDate >= from && r.TourDate < to && counted.Contains(r.ReservationStatus!.Code))
            .Select(r => new
            {
                r.TourDate.Month,
                r.BranchId,
                Operator = r.AllianceId == null ? (Guid?)null : r.Alliance!.OperatorCompanyId,
                Reservant = r.AllianceId == null ? (Guid?)null : r.Alliance!.ReservantCompanyId,
                r.NumberOfParticipants,
            })
            .ToListAsync(ct);

        // En una reserva directa la sucursal es de la operadora. Se busca aparte para contar también las de sucursales eliminadas.
        var directBranches = rows.Where(r => r.Operator is null).Select(r => r.BranchId).Distinct().ToList();
        var branchCompany = await db.Branches.IgnoreQueryFilters().Where(b => directBranches.Contains(b.BranchId))
            .ToDictionaryAsync(b => b.BranchId, b => b.CompanyId, ct);

        var perCompany = rows
            .SelectMany(r => new[] { (r.Month, Company: r.Operator ?? branchCompany[r.BranchId], r.NumberOfParticipants), (r.Month, Company: r.Reservant ?? Guid.Empty, r.NumberOfParticipants) })
            .Where(x => x.Company != Guid.Empty)
            .GroupBy(x => (x.Month, x.Company))
            .Select(g => (g.Key.Month, g.Key.Company, Count: g.Count(), People: g.Sum(x => x.NumberOfParticipants)))
            .ToList();

        var ids = perCompany.Select(x => x.Company).Distinct().ToList();
        var companies = await db.Companies.AsNoTracking().Where(c => ids.Contains(c.CompanyId))
            .Select(c => new { c.CompanyId, c.CommercialName, Type = c.CompanyType!.Code })
            .ToDictionaryAsync(c => c.CompanyId, ct);

        return perCompany
            .Select(x => new BillingRowDto($"{year:D4}-{x.Month:D2}", x.Company,
                companies.TryGetValue(x.Company, out var c) ? c.CommercialName : "?",
                companies.TryGetValue(x.Company, out var t) ? t.Type : "?", x.Count, x.People))
            .OrderBy(r => r.Month).ThenBy(r => r.CompanyName)
            .ToList();
    }

    public async Task<PagedResult<AuditEntryDto>> AuditAsync(
        string? entity, DateOnly? from, DateOnly? to, PageQuery page, CancellationToken ct)
    {
        var q = db.AuditLogs.AsNoTracking();
        if (!user.IsSuperAdmin)
        {
            var own = user.CompanyId;
            q = q.Where(a => a.CompanyId == own);
        }
        if (!string.IsNullOrWhiteSpace(entity)) q = q.Where(a => a.EntityName == entity);
        if (from is { } f) { var fd = f.ToDateTime(TimeOnly.MinValue); q = q.Where(a => a.OccurredAt >= fd); }
        if (to is { } t) { var td = t.AddDays(1).ToDateTime(TimeOnly.MinValue); q = q.Where(a => a.OccurredAt < td); }

        var total = await q.CountAsync(ct);
        var rows = await q.OrderByDescending(a => a.OccurredAt)
            .Skip(page.Skip).Take(page.SafeSize).ToListAsync(ct);
        var userIds = rows.Where(a => a.UserId != null).Select(a => a.UserId!.Value).Distinct().ToList();
        var emails = await db.Users.IgnoreQueryFilters().Where(u => userIds.Contains(u.UserId))
            .ToDictionaryAsync(u => u.UserId, u => u.Email, ct);
        var items = rows.Select(a => new AuditEntryDto(a.AuditLogId, a.OccurredAt, a.UserId,
                a.UserId is { } id && emails.TryGetValue(id, out var e) ? e : null,
                a.CompanyId, a.Action, a.EntityName, a.RecordId, a.PreviousValues, a.NewValues, a.IpAddress))
            .ToList();
        return new(items, total, page.SafePage, page.SafeSize);
    }
}
