namespace GestorReservas.Application.Abstractions;

/// <summary>Usuario de la petición actual. Sin autenticación, UserId es null y no tiene permisos.</summary>
public interface ICurrentUser
{
    Guid? UserId { get; }
    Guid? CompanyId { get; }
    Guid? BranchId { get; }
    bool IsSuperAdmin { get; }
    bool HasPermission(string permissionCode);
    /// <summary>La petición viene de una web conectada (bloque 12): actúa por la empresa, a nombre de quien la conectó.</summary>
    bool IsIntegration => false;
}

/// <summary>Datos de la petición que se guardan en la auditoría (spec 2.12).</summary>
public interface IRequestInfo
{
    Guid CorrelationId { get; }
    string? IpAddress { get; }
    string? UserAgent { get; }
}

public interface IClock
{
    DateTime UtcNow { get; }
}

public sealed class SystemClock : IClock
{
    public DateTime UtcNow => DateTime.UtcNow;
}
