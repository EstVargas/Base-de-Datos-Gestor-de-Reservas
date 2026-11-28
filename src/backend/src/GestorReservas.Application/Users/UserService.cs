using GestorReservas.Application.Abstractions;
using GestorReservas.Application.Auth;
using GestorReservas.Application.Common;
using GestorReservas.Domain.Common;
using GestorReservas.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace GestorReservas.Application.Users;

public sealed record CreateUserRequest(
    Guid? CompanyId, Guid? BranchId, string Role, string FirstName, string LastName, string Email, string? Phone, string Password);

public sealed record UpdateUserRequest(Guid? BranchId, string FirstName, string LastName, string? Phone);

public sealed record AssignRoleRequest(string Role);
public sealed record ResetPasswordRequest(string NewPassword);
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

public sealed record UserDto(
    Guid UserId, Guid? CompanyId, Guid? BranchId, string Role, string Status,
    string FirstName, string LastName, string Email, string? Phone, DateTime? LastLoginAt, DateTime? LockedUntil);

public sealed record PermissionExceptionRequest(bool IsGranted, DateTime? ExpiresAt, string? Reason);

public sealed record PermissionExceptionDto(string Code, bool IsGranted, DateTime? ExpiresAt, string? Reason, DateTime GrantedAt, DateTime? RevokedAt);

public sealed record UserPermissionsDto(Guid UserId, string Role, IReadOnlyList<string> Effective, IReadOnlyList<PermissionExceptionDto> Exceptions);

/// <summary>Usuarios, roles y excepciones de permisos (spec 2.3, 3.1, 3.4).</summary>
public sealed class UserService(
    IAppDbContext db, ICurrentUser user, Catalogs catalogs, IPasswordHasher hasher, AuthService auth, IClock clock)
{
    private static readonly string[] Statuses = [Codes.Status.Active, Codes.Status.Inactive, Codes.Status.Suspended];
    private static readonly string[] CompanyRoles = [Codes.Role.CompanyAdmin, Codes.Role.Operator, Codes.Role.ReservantAgent];

    private static IQueryable<UserDto> Project(IQueryable<User> q) => q.Select(u => new UserDto(
        u.UserId, u.CompanyId, u.BranchId, u.Role!.Code, u.UserStatus!.Code, u.FirstName, u.LastName, u.Email, u.Phone,
        u.LastLoginAt, u.LockedUntil));

    public async Task<PagedResult<UserDto>> ListAsync(Guid? companyId, string? search, PageQuery page, CancellationToken ct)
    {
        var q = db.Users.AsQueryable();
        if (companyId is { } cid) q = q.Where(u => u.CompanyId == cid);
        if (!string.IsNullOrWhiteSpace(search))
            q = q.Where(u => u.Email.Contains(search) || u.FirstName.Contains(search) || u.LastName.Contains(search));
        var total = await q.CountAsync(ct);
        var items = await Project(q.OrderBy(u => u.LastName).ThenBy(u => u.FirstName)).Skip(page.Skip).Take(page.SafeSize).ToListAsync(ct);
        return new(items, total, page.SafePage, page.SafeSize);
    }

    public async Task<UserDto> GetAsync(Guid id, CancellationToken ct) =>
        await Project(db.Users.Where(u => u.UserId == id)).FirstOrDefaultAsync(ct) ?? throw new NotFoundException("User");

    public async Task<UserDto> CreateAsync(CreateUserRequest r, CancellationToken ct)
    {
        new Validator()
            .Required(r.FirstName, "firstName", 100)
            .Required(r.LastName, "lastName", 100)
            .Email(r.Email, "email", required: true)
            .MaxLength(r.Phone, "phone", 50)
            .Check(IsStrongPassword(r.Password), "password", PasswordRule)
            .ThrowIfInvalid();

        var role = (r.Role ?? "").Trim().ToUpperInvariant();
        Guid? companyId = null;
        if (role == Codes.Role.SuperAdmin)
        {
            if (!user.IsSuperAdmin)
                throw new ForbiddenException("Only the Super Admin can create another Super Admin.");
        }
        else
        {
            companyId = user.ActingCompany(r.CompanyId);
        }

        var email = r.Email.Trim();
        if (await db.Users.IgnoreQueryFilters().AnyAsync(u => u.Email == email, ct))
            throw new ConflictException("duplicate_email", "A user with this email already exists.");

        var entity = new User
        {
            UserId = Guid.CreateVersion7(),
            CompanyId = companyId,
            UserStatusId = await catalogs.IdAsync<UserStatus>(Codes.Status.Active, ct),
            FirstName = r.FirstName.Trim(),
            LastName = r.LastName.Trim(),
            Email = email,
            Phone = r.Phone?.Trim(),
        };
        entity.RoleId = await ResolveRoleAsync(role, companyId, ct);
        entity.BranchId = await ResolveBranchAsync(role, companyId, r.BranchId, ct);
        entity.PasswordHash = hasher.Hash(entity, r.Password);
        db.Users.Add(entity);
        await db.SaveChangesAsync(ct);
        return await GetAsync(entity.UserId, ct);
    }

    public async Task<UserDto> UpdateAsync(Guid id, UpdateUserRequest r, CancellationToken ct)
    {
        new Validator()
            .Required(r.FirstName, "firstName", 100)
            .Required(r.LastName, "lastName", 100)
            .MaxLength(r.Phone, "phone", 50)
            .ThrowIfInvalid();
        var entity = await LoadAsync(id, ct);
        entity.FirstName = r.FirstName.Trim();
        entity.LastName = r.LastName.Trim();
        entity.Phone = r.Phone?.Trim();
        entity.BranchId = await ResolveBranchAsync(entity.Role!.Code, entity.CompanyId, r.BranchId, ct);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    /// <summary>Spec 3.4: un Administrador de Empresa no puede asignar Super Admin ni actuar fuera de su empresa.</summary>
    public async Task<UserDto> AssignRoleAsync(Guid id, AssignRoleRequest r, CancellationToken ct)
    {
        var entity = await LoadAsync(id, ct);
        var role = (r.Role ?? "").Trim().ToUpperInvariant();
        if (role == Codes.Role.SuperAdmin || entity.CompanyId is null)
            throw new ForbiddenException("The Super Admin role can't be assigned or removed here.");
        entity.RoleId = await ResolveRoleAsync(role, entity.CompanyId, ct);
        entity.BranchId = await ResolveBranchAsync(role, entity.CompanyId, entity.BranchId, ct);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<UserDto> SetStatusAsync(Guid id, StatusRequest r, CancellationToken ct)
    {
        var entity = await LoadAsync(id, ct);
        if (entity.UserId == user.UserId)
            throw new BusinessRuleException("self_status", "You can't change your own status.");
        entity.UserStatusId = await catalogs.RequireCodeAsync<UserStatus>(r.Status, "status", Statuses, ct);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    /// <summary>Restablece la contraseña. Cierra todas las sesiones del usuario y lo desbloquea.</summary>
    public async Task ResetPasswordAsync(Guid id, ResetPasswordRequest r, CancellationToken ct)
    {
        new Validator().Check(IsStrongPassword(r.NewPassword), "newPassword", PasswordRule).ThrowIfInvalid();
        var entity = await LoadAsync(id, ct);
        SetPassword(entity, r.NewPassword);
        await db.SaveChangesAsync(ct);
    }

    public async Task ChangeOwnPasswordAsync(ChangePasswordRequest r, CancellationToken ct)
    {
        new Validator().Check(IsStrongPassword(r.NewPassword), "newPassword", PasswordRule).ThrowIfInvalid();
        var entity = await db.Users.FirstOrDefaultAsync(u => u.UserId == user.UserId, ct) ?? throw new NotFoundException("User");
        if (hasher.Verify(entity, entity.PasswordHash, r.CurrentPassword ?? "") == PasswordCheck.Failed)
            throw new ValidationException(new Dictionary<string, string[]> { ["currentPassword"] = ["Incorrect password."] });
        SetPassword(entity, r.NewPassword);
        await db.SaveChangesAsync(ct);
    }

    public async Task<UserPermissionsDto> GetPermissionsAsync(Guid id, CancellationToken ct)
    {
        var entity = await db.Users.Include(u => u.Role).FirstOrDefaultAsync(u => u.UserId == id, ct) ?? throw new NotFoundException("User");
        var effective = await auth.GetEffectivePermissionsAsync(entity, ct);
        var exceptions = await db.UserPermissions
            .Where(p => p.UserId == id)
            .OrderBy(p => p.Permission!.Code)
            .Select(p => new PermissionExceptionDto(p.Permission!.Code, p.IsGranted, p.ExpiresAt, p.Reason, p.GrantedAt, p.RevokedAt))
            .ToListAsync(ct);
        return new(id, entity.Role!.Code, effective.Order().ToList(), exceptions);
    }

    /// <summary>
    /// Concede o niega un permiso puntual. Solo se puede conceder un permiso que uno mismo tiene,
    /// para que nadie se eleve privilegios a través de otro usuario.
    /// </summary>
    public async Task<UserPermissionsDto> SetPermissionAsync(Guid id, string code, PermissionExceptionRequest r, CancellationToken ct)
    {
        var entity = await LoadAsync(id, ct);
        var permission = await db.Permissions.FirstOrDefaultAsync(p => p.Code == code, ct) ?? throw new NotFoundException("Permission");
        if (r.IsGranted && !user.IsSuperAdmin && !user.HasPermission(code))
            throw new ForbiddenException("You can only grant permissions you have yourself.");
        new Validator().MaxLength(r.Reason, "reason", 500)
            .Check(r.ExpiresAt is null || r.ExpiresAt > clock.UtcNow, "expiresAt", "Must be in the future.")
            .ThrowIfInvalid();

        // UX_UserPermission_UserId_PermissionId: una sola fila por usuario y permiso, aunque esté revocada o eliminada.
        var row = await db.UserPermissions.IgnoreQueryFilters()
            .FirstOrDefaultAsync(p => p.UserId == id && p.PermissionId == permission.PermissionId, ct);
        if (row is null)
        {
            row = new UserPermission { UserPermissionId = Guid.CreateVersion7(), UserId = id, PermissionId = permission.PermissionId };
            db.UserPermissions.Add(row);
        }
        row.IsGranted = r.IsGranted;
        row.ExpiresAt = r.ExpiresAt;
        row.Reason = r.Reason?.Trim();
        row.GrantedBy = user.UserId!.Value;
        row.GrantedAt = clock.UtcNow;
        row.RevokedAt = null;
        row.RevokedBy = null;
        row.DeletedAt = null;
        row.DeletedBy = null;
        await db.SaveChangesAsync(ct);
        return await GetPermissionsAsync(entity.UserId, ct);
    }

    /// <summary>Quita la excepción: el usuario vuelve a tener solo los permisos de su rol.</summary>
    public async Task<UserPermissionsDto> RevokePermissionAsync(Guid id, string code, CancellationToken ct)
    {
        await LoadAsync(id, ct);
        var row = await db.UserPermissions.FirstOrDefaultAsync(p => p.UserId == id && p.Permission!.Code == code, ct);
        if (row is not null && row.RevokedAt is null)
        {
            row.RevokedAt = clock.UtcNow;
            row.RevokedBy = user.UserId;
            await db.SaveChangesAsync(ct);
        }
        return await GetPermissionsAsync(id, ct);
    }

    // ---------- Ayudantes ----------

    public const string PasswordRule = "At least 8 characters, with letters and numbers.";

    public static bool IsStrongPassword(string? p) =>
        p is { Length: >= 8 and <= 128 } && p.Any(char.IsLetter) && p.Any(char.IsDigit);

    private void SetPassword(User entity, string password)
    {
        entity.PasswordHash = hasher.Hash(entity, password);
        entity.PasswordChangedAt = clock.UtcNow;
        entity.FailedLoginAttempts = 0;
        entity.LockedUntil = null;
    }

    /// <summary>Carga un usuario editable: de la propia empresa, nunca un Super Admin (salvo para otro Super Admin).</summary>
    private async Task<User> LoadAsync(Guid id, CancellationToken ct)
    {
        var entity = await db.Users.Include(u => u.Role).FirstOrDefaultAsync(u => u.UserId == id, ct) ?? throw new NotFoundException("User");
        if (entity.CompanyId is { } cid) user.EnsureCompany(cid);
        else if (!user.IsSuperAdmin) throw new NotFoundException("User");
        return entity;
    }

    /// <summary>El rol debe calzar con el tipo de empresa: Operador en operadoras, Agente en reservantes.</summary>
    private async Task<Guid> ResolveRoleAsync(string role, Guid? companyId, CancellationToken ct)
    {
        if (role == Codes.Role.SuperAdmin)
            return await catalogs.IdAsync<Role>(role, ct);
        if (!CompanyRoles.Contains(role))
            throw new ValidationException(new Dictionary<string, string[]> { ["role"] = [$"Use one of: {string.Join(", ", CompanyRoles)}."] });

        var companyType = await db.Companies.IgnoreQueryFilters([QueryFilters.Tenant])
            .Where(c => c.CompanyId == companyId).Select(c => c.CompanyType!.Code).FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException("Company");
        if (role == Codes.Role.Operator && companyType != Codes.CompanyType.Operator)
            throw new BusinessRuleException("role_company_mismatch", "The Operator role is only for tour operator companies.");
        if (role == Codes.Role.ReservantAgent && companyType != Codes.CompanyType.Reservant)
            throw new BusinessRuleException("role_company_mismatch", "The Reservant Agent role is only for reservant companies.");
        return await catalogs.IdAsync<Role>(role, ct);
    }

    /// <summary>Spec 4.4: sucursal obligatoria para Operador y Agente, opcional para el administrador.</summary>
    private async Task<Guid?> ResolveBranchAsync(string role, Guid? companyId, Guid? branchId, CancellationToken ct)
    {
        var required = role is Codes.Role.Operator or Codes.Role.ReservantAgent;
        if (branchId is null)
        {
            if (required)
                throw new ValidationException(new Dictionary<string, string[]> { ["branchId"] = ["Required for this role."] });
            return null;
        }
        var ok = await db.Branches.IgnoreQueryFilters([QueryFilters.Tenant])
            .AnyAsync(b => b.BranchId == branchId && b.CompanyId == companyId, ct);
        if (!ok)
            throw new ValidationException(new Dictionary<string, string[]> { ["branchId"] = ["Branch not found in this company."] });
        return branchId;
    }
}

