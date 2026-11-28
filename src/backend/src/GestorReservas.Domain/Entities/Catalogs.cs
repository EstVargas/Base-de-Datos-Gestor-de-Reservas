using GestorReservas.Domain.Common;

namespace GestorReservas.Domain.Entities;

public class CompanyStatus : CatalogEntity { }
public class BranchStatus : CatalogEntity { }
public class UserStatus : CatalogEntity { }
public class TourStatus : CatalogEntity { }
public class ScheduleStatus : CatalogEntity { }
public class ReservationStatus : CatalogEntity { }
public class AllianceStatus : CatalogEntity { }
public class CompanyType : CatalogEntity { }

public class Role : CatalogEntity
{
    public bool IsSystem { get; set; } = true;
    public ICollection<RolePermission> RolePermissions { get; set; } = [];
}

public class Permission : AuditableEntity
{
    public Guid PermissionId { get; set; }
    public string Code { get; set; } = "";
    public string Module { get; set; } = "";
    public string Action { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public int DisplayOrder { get; set; }
    public bool IsSystem { get; set; } = true;
    public bool IsActive { get; set; } = true;
}

/// <summary>Tabla puente sin columnas de auditoría.</summary>
public class RolePermission
{
    public Guid RoleId { get; set; }
    public Guid PermissionId { get; set; }
    public Role? Role { get; set; }
    public Permission? Permission { get; set; }
}
