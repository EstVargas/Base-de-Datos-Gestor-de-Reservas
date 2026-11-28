using GestorReservas.Application.Auth;
using GestorReservas.Domain.Common;
using GestorReservas.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace GestorReservas.Infrastructure.Persistence;

/// <summary>
/// Crea el primer Super Administrador si todavía no existe ninguno.
/// Se activa con Bootstrap:SuperAdminEmail y Bootstrap:SuperAdminPassword. Después de la primera vez se puede quitar.
/// </summary>
public sealed class SuperAdminBootstrapper(AppDbContext db, IPasswordHasher hasher, ILogger<SuperAdminBootstrapper> log)
{
    public async Task<bool> EnsureAsync(string? email, string? password, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            return false;

        var role = await db.Roles.FirstOrDefaultAsync(r => r.Code == Codes.Role.SuperAdmin, ct);
        var active = await db.UserStatuses.FirstOrDefaultAsync(s => s.Code == Codes.Status.Active, ct);
        if (role is null || active is null)
        {
            log.LogError("Catalogs are not seeded. Run database/seed/01_Catalogos.sql first.");
            return false;
        }

        var exists = await db.Users.IgnoreQueryFilters().AnyAsync(u => u.RoleId == role.Id && u.DeletedAt == null, ct);
        if (exists)
            return false;

        var user = new User
        {
            UserId = Guid.CreateVersion7(),
            CompanyId = null,
            RoleId = role.Id,
            UserStatusId = active.Id,
            FirstName = "Super",
            LastName = "Admin",
            Email = email.Trim(),
        };
        user.PasswordHash = hasher.Hash(user, password);
        db.Users.Add(user);
        await db.SaveChangesAsync(ct);
        log.LogInformation("Created the first Super Admin user {Email}.", user.Email);
        return true;
    }
}
