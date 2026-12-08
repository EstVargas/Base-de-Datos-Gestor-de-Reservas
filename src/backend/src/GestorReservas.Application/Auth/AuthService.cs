using GestorReservas.Application.Abstractions;
using GestorReservas.Domain.Common;
using GestorReservas.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace GestorReservas.Application.Auth;

/// <summary>Inicio de sesión y renovación de tokens.</summary>
public sealed class AuthService(IAppDbContext db, IPasswordHasher hasher, ITokenService tokens, IClock clock)
{
    public const int MaxFailedAttempts = 5;
    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    public async Task<(AuthResult? Result, AuthError? Error)> LoginAsync(LoginRequest request, CancellationToken ct = default)
    {
        var email = (request.Email ?? "").Trim();
        // Antes de iniciar sesión no hay empresa, así que se ignora solo el filtro de empresa.
        var user = await db.Users
            .IgnoreQueryFilters([QueryFilters.Tenant])
            .Include(u => u.Role)
            .Include(u => u.UserStatus)
            .FirstOrDefaultAsync(u => u.Email == email, ct);

        if (user is null)
            return (null, AuthError.InvalidCredentials);

        var now = clock.UtcNow;
        if (user.LockedUntil is { } until && until > now)
            return (null, AuthError.LockedOut);

        var check = hasher.Verify(user, user.PasswordHash, request.Password ?? "");
        if (check == PasswordCheck.Failed)
        {
            user.FailedLoginAttempts++;
            if (user.FailedLoginAttempts >= MaxFailedAttempts)
            {
                user.LockedUntil = now.Add(LockoutDuration);
                user.FailedLoginAttempts = 0;
            }
            await db.SaveChangesAsync(ct);
            return (null, AuthError.InvalidCredentials);
        }

        if (user.UserStatus?.Code != Codes.Status.Active)
            return (null, AuthError.Inactive);

        if (check == PasswordCheck.SuccessRehashNeeded)
            user.PasswordHash = hasher.Hash(user, request.Password!);

        user.FailedLoginAttempts = 0;
        user.LockedUntil = null;
        user.LastLoginAt = now;
        await db.SaveChangesAsync(ct);

        return (await BuildResultAsync(user, ct), null);
    }

    public async Task<(AuthResult? Result, AuthError? Error)> RefreshAsync(RefreshRequest request, CancellationToken ct = default)
    {
        var data = await tokens.ReadRefreshTokenAsync(request.RefreshToken ?? "");
        if (data is null)
            return (null, AuthError.InvalidToken);

        var user = await db.Users
            .IgnoreQueryFilters([QueryFilters.Tenant])
            .Include(u => u.Role)
            .Include(u => u.UserStatus)
            .FirstOrDefaultAsync(u => u.UserId == data.UserId, ct);

        // Cambiar la contraseña invalida todos los refresh tokens anteriores.
        if (user is null || PasswordStamp(user) != data.PasswordStamp)
            return (null, AuthError.InvalidToken);
        if (user.UserStatus?.Code != Codes.Status.Active)
            return (null, AuthError.Inactive);

        return (await BuildResultAsync(user, ct), null);
    }

    public async Task<IReadOnlySet<string>> GetEffectivePermissionsAsync(User user, CancellationToken ct = default)
    {
        var rolePermissions = await db.RolePermissions
            .Where(rp => rp.RoleId == user.RoleId && rp.Permission!.IsActive)
            .Select(rp => rp.Permission!.Code)
            .ToListAsync(ct);

        var exceptions = await db.UserPermissions
            .IgnoreQueryFilters([QueryFilters.Tenant])
            .Where(up => up.UserId == user.UserId)
            .Select(up => new PermissionException(up.Permission!.Code, up.IsGranted, up.ExpiresAt, up.RevokedAt))
            .ToListAsync(ct);

        return PermissionResolver.Resolve(rolePermissions, exceptions, clock.UtcNow);
    }

    /// <summary>OPERATOR o RESERVANT; null para el Super Admin. La web lo usa para mostrar u ocultar Reservar.</summary>
    public async Task<string?> GetCompanyTypeAsync(User user, CancellationToken ct) =>
        user.CompanyId is null ? null
            : await db.Companies.IgnoreQueryFilters([QueryFilters.Tenant])
                .Where(c => c.CompanyId == user.CompanyId).Select(c => c.CompanyType!.Code).FirstOrDefaultAsync(ct);

    public static long PasswordStamp(User user) => (user.PasswordChangedAt ?? user.CreatedAt).Ticks;

    private async Task<AuthResult> BuildResultAsync(User user, CancellationToken ct)
    {
        var permissions = await GetEffectivePermissionsAsync(user, ct);
        var roleCode = user.Role?.Code ?? "";
        var pair = tokens.Issue(new TokenSubject(
            user.UserId, user.CompanyId, user.BranchId, roleCode, user.Email, permissions, PasswordStamp(user)));
        var profile = new UserProfile(
            user.UserId, user.Email, user.FirstName, user.LastName, roleCode, user.CompanyId, user.BranchId,
            await GetCompanyTypeAsync(user, ct), permissions.OrderBy(p => p).ToList());
        return new AuthResult(pair, profile);
    }
}
