using GestorReservas.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace GestorReservas.Application.Abstractions;

/// <summary>Acceso a datos para los casos de uso. Las consultas ya vienen filtradas por empresa y por eliminación lógica.</summary>
public interface IAppDbContext
{
    DbSet<CompanyStatus> CompanyStatuses { get; }
    DbSet<BranchStatus> BranchStatuses { get; }
    DbSet<UserStatus> UserStatuses { get; }
    DbSet<TourStatus> TourStatuses { get; }
    DbSet<ScheduleStatus> ScheduleStatuses { get; }
    DbSet<ReservationStatus> ReservationStatuses { get; }
    DbSet<AllianceStatus> AllianceStatuses { get; }
    DbSet<CompanyType> CompanyTypes { get; }
    DbSet<Role> Roles { get; }
    DbSet<Permission> Permissions { get; }
    DbSet<RolePermission> RolePermissions { get; }
    DbSet<Company> Companies { get; }
    DbSet<Branch> Branches { get; }
    DbSet<Alliance> Alliances { get; }
    DbSet<User> Users { get; }
    DbSet<UserPermission> UserPermissions { get; }
    DbSet<Tour> Tours { get; }
    DbSet<TourSchedule> TourSchedules { get; }
    DbSet<InclusionItem> InclusionItems { get; }
    DbSet<TourInclusion> TourInclusions { get; }
    DbSet<OperationCalendar> OperationCalendars { get; }
    DbSet<OperationCalendarException> OperationCalendarExceptions { get; }
    DbSet<Reservation> Reservations { get; }
    DbSet<Participant> Participants { get; }
    DbSet<NotificationTemplate> NotificationTemplates { get; }
    DbSet<Notification> Notifications { get; }
    DbSet<AuditLog> AuditLogs { get; }
    DbSet<FileAttachment> FileAttachments { get; }
    DbSet<ReservationStatusHistory> ReservationStatusHistories { get; }
    DbSet<PriceHistory> PriceHistories { get; }
    DbSet<AllianceTourCommission> AllianceTourCommissions { get; }
    DbSet<TourCancellationRule> TourCancellationRules { get; }
    DbSet<Settlement> Settlements { get; }
    DbSet<WebsiteConnection> WebsiteConnections { get; }
    DbSet<WebsiteProduct> WebsiteProducts { get; }
    DbSet<WebsiteBooking> WebsiteBookings { get; }

    DbSet<T> Set<T>() where T : class;

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

/// <summary>Nombres de los filtros globales de EF, para poder ignorarlos de forma explícita.</summary>
public static class QueryFilters
{
    public const string SoftDelete = "SoftDelete";
    public const string Tenant = "Tenant";
}
