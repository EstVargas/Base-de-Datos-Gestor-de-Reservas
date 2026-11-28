namespace GestorReservas.Application.Auth;

public sealed record PermissionException(string Code, bool IsGranted, DateTime? ExpiresAt, DateTime? RevokedAt);

/// <summary>
/// Permisos efectivos de un usuario (spec 3.4):
/// permisos del rol + concesiones del usuario, menos las denegaciones explícitas.
/// Una denegación (IsGranted = false) siempre gana. Las excepciones vencidas o revocadas no cuentan.
/// </summary>
public static class PermissionResolver
{
    public static IReadOnlySet<string> Resolve(
        IEnumerable<string> rolePermissions,
        IEnumerable<PermissionException> userExceptions,
        DateTime utcNow)
    {
        var effective = new HashSet<string>(rolePermissions, StringComparer.Ordinal);
        var active = userExceptions
            .Where(e => e.RevokedAt is null && (e.ExpiresAt is null || e.ExpiresAt > utcNow))
            .ToList();

        foreach (var grant in active.Where(e => e.IsGranted))
            effective.Add(grant.Code);

        foreach (var deny in active.Where(e => !e.IsGranted))
            effective.Remove(deny.Code);

        return effective;
    }
}
