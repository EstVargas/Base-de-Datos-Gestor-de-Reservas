using GestorReservas.Application.Abstractions;
using GestorReservas.Application.Common;
using Microsoft.EntityFrameworkCore;

namespace GestorReservas.Application.Admin;

public sealed record RoleDto(string Code, string Name, string? Description, IReadOnlyList<string> Permissions);
public sealed record PermissionDto(string Code, string Module, string Name, string? Description);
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
