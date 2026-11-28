using GestorReservas.Domain.Common;

namespace GestorReservas.Domain.Entities;

public class User : SoftDeletableEntity
{
    public Guid UserId { get; set; }
    /// <summary>NULL solo para el Super Administrador (usuario de plataforma).</summary>
    public Guid? CompanyId { get; set; }
    public Guid? BranchId { get; set; }
    public Guid RoleId { get; set; }
    public Guid UserStatusId { get; set; }
    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";
    public string Email { get; set; } = "";
    public string? Phone { get; set; }
    public string PasswordHash { get; set; } = "";
    public int FailedLoginAttempts { get; set; }
    public DateTime? LockedUntil { get; set; }
    public DateTime? LastLoginAt { get; set; }
    public DateTime? PasswordChangedAt { get; set; }

    public Company? Company { get; set; }
    public Branch? Branch { get; set; }
    public Role? Role { get; set; }
    public UserStatus? UserStatus { get; set; }
    public ICollection<UserPermission> UserPermissions { get; set; } = [];
}

/// <summary>Excepción de permiso por usuario. IsGranted = false es un DENY explícito que gana sobre el rol (spec 3.4).</summary>
public class UserPermission : SoftDeletableEntity
{
    public Guid UserPermissionId { get; set; }
    public Guid UserId { get; set; }
    public Guid PermissionId { get; set; }
    public bool IsGranted { get; set; } = true;
    public DateTime? ExpiresAt { get; set; }
    public string? Reason { get; set; }
    public Guid GrantedBy { get; set; }
    public DateTime GrantedAt { get; set; }
    public DateTime? RevokedAt { get; set; }
    public Guid? RevokedBy { get; set; }

    public User? User { get; set; }
    public Permission? Permission { get; set; }
}
