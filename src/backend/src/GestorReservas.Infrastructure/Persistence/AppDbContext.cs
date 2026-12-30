using System.Text.Json;
using GestorReservas.Application.Abstractions;
using GestorReservas.Domain.Common;
using GestorReservas.Domain.Entities;
using GestorReservas.Domain.Rules;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GestorReservas.Infrastructure.Persistence;

/// <summary>
/// Contexto de EF mapeado sobre el esquema existente (database/schema). Nunca crea ni migra tablas.
/// Aplica dos filtros globales: eliminación lógica y empresa del usuario (spec 3.4, punto 6).
/// Al guardar, completa la auditoría y escribe AuditLog (spec 2.12).
/// </summary>
public sealed class AppDbContext(DbContextOptions<AppDbContext> options, ICurrentUser currentUser, IRequestInfo requestInfo, IClock clock)
    : DbContext(options), IAppDbContext
{
    /// <summary>CreatedBy para acciones del sistema sin usuario (igual que en el seed).</summary>
    public static readonly Guid SystemUserId = Guid.Parse("00000000-0000-0000-0000-000000000001");

    // Leídos por los filtros globales. EF los evalúa por instancia de contexto.
    private Guid? TenantId => currentUser.CompanyId;
    private bool IsSuperAdmin => currentUser.IsSuperAdmin;

    public DbSet<CompanyStatus> CompanyStatuses => Set<CompanyStatus>();
    public DbSet<BranchStatus> BranchStatuses => Set<BranchStatus>();
    public DbSet<UserStatus> UserStatuses => Set<UserStatus>();
    public DbSet<TourStatus> TourStatuses => Set<TourStatus>();
    public DbSet<ScheduleStatus> ScheduleStatuses => Set<ScheduleStatus>();
    public DbSet<ReservationStatus> ReservationStatuses => Set<ReservationStatus>();
    public DbSet<AllianceStatus> AllianceStatuses => Set<AllianceStatus>();
    public DbSet<CompanyType> CompanyTypes => Set<CompanyType>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<Permission> Permissions => Set<Permission>();
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();
    public DbSet<Company> Companies => Set<Company>();
    public DbSet<Branch> Branches => Set<Branch>();
    public DbSet<Alliance> Alliances => Set<Alliance>();
    public DbSet<User> Users => Set<User>();
    public DbSet<UserPermission> UserPermissions => Set<UserPermission>();
    public DbSet<Tour> Tours => Set<Tour>();
    public DbSet<TourSchedule> TourSchedules => Set<TourSchedule>();
    public DbSet<InclusionItem> InclusionItems => Set<InclusionItem>();
    public DbSet<TourInclusion> TourInclusions => Set<TourInclusion>();
    public DbSet<OperationCalendar> OperationCalendars => Set<OperationCalendar>();
    public DbSet<OperationCalendarException> OperationCalendarExceptions => Set<OperationCalendarException>();
    public DbSet<Reservation> Reservations => Set<Reservation>();
    public DbSet<Participant> Participants => Set<Participant>();
    public DbSet<NotificationTemplate> NotificationTemplates => Set<NotificationTemplate>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<FileAttachment> FileAttachments => Set<FileAttachment>();
    public DbSet<ReservationStatusHistory> ReservationStatusHistories => Set<ReservationStatusHistory>();
    public DbSet<PriceHistory> PriceHistories => Set<PriceHistory>();
    public DbSet<AllianceTourCommission> AllianceTourCommissions => Set<AllianceTourCommission>();
    public DbSet<TourCancellationRule> TourCancellationRules => Set<TourCancellationRule>();
    public DbSet<Settlement> Settlements => Set<Settlement>();
    public DbSet<WebsiteConnection> WebsiteConnections => Set<WebsiteConnection>();
    public DbSet<WebsiteProduct> WebsiteProducts => Set<WebsiteProduct>();
    public DbSet<WebsiteBooking> WebsiteBookings => Set<WebsiteBooking>();

    protected override void ConfigureConventions(ModelConfigurationBuilder builder)
    {
        builder.Properties<decimal>().HavePrecision(18, 2);
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        // ---------- Catálogos ----------
        Catalog<CompanyStatus>(b, "CompanyStatus");
        Catalog<BranchStatus>(b, "BranchStatus");
        Catalog<UserStatus>(b, "UserStatus");
        Catalog<TourStatus>(b, "TourStatus");
        Catalog<ScheduleStatus>(b, "ScheduleStatus");
        Catalog<ReservationStatus>(b, "ReservationStatus");
        Catalog<AllianceStatus>(b, "AllianceStatus");
        Catalog<CompanyType>(b, "CompanyType");
        Catalog<Role>(b, "Role");

        b.Entity<Permission>(e => { e.ToTable("Permission"); e.HasKey(x => x.PermissionId); });
        b.Entity<RolePermission>(e =>
        {
            e.ToTable("RolePermission");
            e.HasKey(x => new { x.RoleId, x.PermissionId });
            e.HasOne(x => x.Role).WithMany(r => r.RolePermissions).HasForeignKey(x => x.RoleId);
            e.HasOne(x => x.Permission).WithMany().HasForeignKey(x => x.PermissionId);
        });

        // ---------- Organización ----------
        b.Entity<Company>(e =>
        {
            e.ToTable("Company");
            e.HasKey(x => x.CompanyId);
            e.HasOne(x => x.CompanyType).WithMany().HasForeignKey(x => x.CompanyTypeId);
            e.HasOne(x => x.CompanyStatus).WithMany().HasForeignKey(x => x.CompanyStatusId);
            e.HasMany(x => x.Branches).WithOne(x => x.Company).HasForeignKey(x => x.CompanyId);
            SoftDelete(e);
            // La propia empresa y las que tienen una alianza con ella (para ver nombres de socios).
            // Una alianza pendiente o rechazada no da acceso a nada: la otra empresa todavía no aceptó.
            e.HasQueryFilter(QueryFilters.Tenant, x => IsSuperAdmin || x.CompanyId == TenantId
                || Alliances.Any(a => Codes.Alliance.Accepted.Contains(a.AllianceStatus!.Code)
                    && ((a.OperatorCompanyId == x.CompanyId && a.ReservantCompanyId == TenantId)
                        || (a.ReservantCompanyId == x.CompanyId && a.OperatorCompanyId == TenantId))));
        });
        b.Entity<Branch>(e =>
        {
            e.ToTable("Branch");
            e.HasKey(x => x.BranchId);
            e.HasOne(x => x.BranchStatus).WithMany().HasForeignKey(x => x.BranchStatusId);
            SoftDelete(e);
            // La operadora ve las sucursales de sus reservantes aliadas (de dónde viene cada reserva).
            e.HasQueryFilter(QueryFilters.Tenant, x => IsSuperAdmin || x.CompanyId == TenantId
                || Alliances.Any(a => a.ReservantCompanyId == x.CompanyId && a.OperatorCompanyId == TenantId
                    && Codes.Alliance.Accepted.Contains(a.AllianceStatus!.Code)));
        });
        b.Entity<Alliance>(e =>
        {
            e.ToTable("Alliance");
            e.HasKey(x => x.AllianceId);
            e.HasOne(x => x.OperatorCompany).WithMany().HasForeignKey(x => x.OperatorCompanyId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne(x => x.ReservantCompany).WithMany().HasForeignKey(x => x.ReservantCompanyId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne(x => x.AllianceStatus).WithMany().HasForeignKey(x => x.AllianceStatusId);
            e.HasMany(x => x.TourCommissions).WithOne(x => x.Alliance).HasForeignKey(x => x.AllianceId);
            e.Property(x => x.ExchangeRate).HasPrecision(18, PaymentRules.ExchangeRateDecimals);
            SoftDelete(e);
            e.HasQueryFilter(QueryFilters.Tenant, x => IsSuperAdmin || x.OperatorCompanyId == TenantId || x.ReservantCompanyId == TenantId);
        });
        b.Entity<AllianceTourCommission>(e =>
        {
            e.ToTable("AllianceTourCommission");
            e.HasKey(x => x.AllianceTourCommissionId);
            e.HasOne(x => x.Tour).WithMany().HasForeignKey(x => x.TourId);
            SoftDelete(e);
            e.HasQueryFilter(QueryFilters.Tenant, x => IsSuperAdmin || Alliances.Any(a => a.AllianceId == x.AllianceId));
        });
        // Una liquidación la ven las dos empresas de su alianza.
        b.Entity<Settlement>(e =>
        {
            e.ToTable("Settlement");
            e.HasKey(x => x.SettlementId);
            e.HasOne(x => x.Alliance).WithMany().HasForeignKey(x => x.AllianceId);
            SoftDelete(e);
            e.HasQueryFilter(QueryFilters.Tenant, x => IsSuperAdmin || Alliances.Any(a => a.AllianceId == x.AllianceId));
        });

        // ---------- Seguridad ----------
        b.Entity<User>(e =>
        {
            e.ToTable("User");
            e.HasKey(x => x.UserId);
            e.HasOne(x => x.Company).WithMany().HasForeignKey(x => x.CompanyId);
            e.HasOne(x => x.Branch).WithMany().HasForeignKey(x => x.BranchId);
            e.HasOne(x => x.Role).WithMany().HasForeignKey(x => x.RoleId);
            e.HasOne(x => x.UserStatus).WithMany().HasForeignKey(x => x.UserStatusId);
            SoftDelete(e);
            e.HasQueryFilter(QueryFilters.Tenant, x => IsSuperAdmin || x.CompanyId == TenantId);
        });
        b.Entity<UserPermission>(e =>
        {
            e.ToTable("UserPermission");
            e.HasKey(x => x.UserPermissionId);
            e.HasOne(x => x.User).WithMany(u => u.UserPermissions).HasForeignKey(x => x.UserId);
            e.HasOne(x => x.Permission).WithMany().HasForeignKey(x => x.PermissionId);
            SoftDelete(e);
            e.HasQueryFilter(QueryFilters.Tenant, x => IsSuperAdmin || x.User!.CompanyId == TenantId);
        });

        // ---------- Operación ----------
        // Un tour lo ve su operadora y las reservantes que tienen una alianza con ella.
        b.Entity<Tour>(e =>
        {
            e.ToTable("Tour");
            e.HasKey(x => x.TourId);
            e.HasOne(x => x.OperatorCompany).WithMany().HasForeignKey(x => x.OperatorCompanyId);
            e.HasOne(x => x.TourStatus).WithMany().HasForeignKey(x => x.TourStatusId);
            e.HasMany(x => x.Schedules).WithOne(x => x.Tour).HasForeignKey(x => x.TourId);
            e.HasMany(x => x.Inclusions).WithOne(x => x.Tour).HasForeignKey(x => x.TourId);
            e.HasMany(x => x.CancellationRules).WithOne(x => x.Tour).HasForeignKey(x => x.TourId);
            e.Property(x => x.NoShowPenaltyPercent).HasPrecision(5, 2);
            SoftDelete(e);
            e.HasQueryFilter(QueryFilters.Tenant, x => IsSuperAdmin || x.OperatorCompanyId == TenantId
                || Alliances.Any(a => a.OperatorCompanyId == x.OperatorCompanyId && a.ReservantCompanyId == TenantId
                    && Codes.Alliance.Accepted.Contains(a.AllianceStatus!.Code)));
        });
        // La lista de una operadora la ven ella y sus reservantes aliadas (para mostrar lo que incluye un tour).
        b.Entity<InclusionItem>(e =>
        {
            e.ToTable("InclusionItem");
            e.HasKey(x => x.InclusionItemId);
            SoftDelete(e);
            e.HasQueryFilter(QueryFilters.Tenant, x => IsSuperAdmin || x.CompanyId == TenantId
                || Alliances.Any(a => a.OperatorCompanyId == x.CompanyId && a.ReservantCompanyId == TenantId
                    && Codes.Alliance.Accepted.Contains(a.AllianceStatus!.Code)));
        });
        b.Entity<TourInclusion>(e =>
        {
            e.ToTable("TourInclusion");
            e.HasKey(x => x.TourInclusionId);
            e.HasOne(x => x.InclusionItem).WithMany().HasForeignKey(x => x.InclusionItemId);
            SoftDelete(e);
            e.HasQueryFilter(QueryFilters.Tenant, x => IsSuperAdmin || Tours.Any(t => t.TourId == x.TourId));
        });
        b.Entity<TourCancellationRule>(e =>
        {
            e.ToTable("TourCancellationRule");
            e.HasKey(x => x.TourCancellationRuleId);
            e.Property(x => x.PenaltyPercent).HasPrecision(5, 2);
            SoftDelete(e);
            e.HasQueryFilter(QueryFilters.Tenant, x => IsSuperAdmin || Tours.Any(t => t.TourId == x.TourId));
        });
        b.Entity<TourSchedule>(e =>
        {
            e.ToTable("TourSchedule");
            e.HasKey(x => x.TourScheduleId);
            e.HasOne(x => x.ScheduleStatus).WithMany().HasForeignKey(x => x.ScheduleStatusId);
            e.HasOne(x => x.OperationCalendar).WithOne(x => x.TourSchedule).HasForeignKey<OperationCalendar>(x => x.TourScheduleId);
            SoftDelete(e);
            e.HasQueryFilter(QueryFilters.Tenant, x => IsSuperAdmin || Tours.Any(t => t.TourId == x.TourId));
        });
        b.Entity<OperationCalendar>(e =>
        {
            e.ToTable("OperationCalendar");
            e.HasKey(x => x.OperationCalendarId);
            e.HasMany(x => x.Exceptions).WithOne(x => x.OperationCalendar).HasForeignKey(x => x.OperationCalendarId);
            SoftDelete(e);
            e.HasQueryFilter(QueryFilters.Tenant, x => IsSuperAdmin || TourSchedules.Any(s => s.TourScheduleId == x.TourScheduleId));
        });
        b.Entity<OperationCalendarException>(e =>
        {
            e.ToTable("OperationCalendarException");
            e.HasKey(x => x.OperationCalendarExceptionId);
            SoftDelete(e);
            e.HasQueryFilter(QueryFilters.Tenant, x => IsSuperAdmin || OperationCalendars.Any(c => c.OperationCalendarId == x.OperationCalendarId));
        });
        // Una reserva la ven las dos empresas de su alianza. Una directa (sin alianza), solo la operadora dueña de la sucursal.
        b.Entity<Reservation>(e =>
        {
            e.ToTable("Reservation");
            e.HasKey(x => x.ReservationId);
            e.HasOne(x => x.Alliance).WithMany().HasForeignKey(x => x.AllianceId);
            e.HasOne(x => x.Branch).WithMany().HasForeignKey(x => x.BranchId);
            e.HasOne(x => x.TourSchedule).WithMany().HasForeignKey(x => x.TourScheduleId);
            e.HasOne(x => x.ReservationStatus).WithMany().HasForeignKey(x => x.ReservationStatusId);
            e.HasMany(x => x.Participants).WithOne(x => x.Reservation).HasForeignKey(x => x.ReservationId);
            e.HasOne(x => x.Settlement).WithMany().HasForeignKey(x => x.SettlementId);
            e.Property(x => x.PenaltyPercent).HasPrecision(5, 2);
            e.Property(x => x.ExchangeRateSnapshot).HasPrecision(18, PaymentRules.ExchangeRateDecimals);
            SoftDelete(e);
            e.HasQueryFilter(QueryFilters.Tenant, x => IsSuperAdmin || Alliances.Any(a => a.AllianceId == x.AllianceId)
                || (x.AllianceId == null && Branches.Any(s => s.BranchId == x.BranchId && s.CompanyId == TenantId)));
        });
        b.Entity<Participant>(e =>
        {
            e.ToTable("Participant");
            e.HasKey(x => x.ParticipantId);
            SoftDelete(e);
            e.HasQueryFilter(QueryFilters.Tenant, x => IsSuperAdmin || Reservations.Any(r => r.ReservationId == x.ReservationId));
        });

        // ---------- Webs conectadas (bloque 12): solo las ve la empresa dueña de la web ----------
        b.Entity<WebsiteConnection>(e =>
        {
            e.ToTable("WebsiteConnection");
            e.HasKey(x => x.WebsiteConnectionId);
            e.HasOne(x => x.Branch).WithMany().HasForeignKey(x => x.BranchId);
            e.HasMany(x => x.Products).WithOne().HasForeignKey(x => x.WebsiteConnectionId);
            SoftDelete(e);
            e.HasQueryFilter(QueryFilters.Tenant, x => IsSuperAdmin || x.CompanyId == TenantId);
        });
        b.Entity<WebsiteProduct>(e =>
        {
            e.ToTable("WebsiteProduct");
            e.HasKey(x => x.WebsiteProductId);
            SoftDelete(e);
            e.HasQueryFilter(QueryFilters.Tenant, x => IsSuperAdmin || WebsiteConnections.Any(c => c.WebsiteConnectionId == x.WebsiteConnectionId));
        });
        b.Entity<WebsiteBooking>(e =>
        {
            e.ToTable("WebsiteBooking");
            e.HasKey(x => x.WebsiteBookingId);
            e.HasOne(x => x.Reservation).WithOne(r => r.WebsiteBooking).HasForeignKey<WebsiteBooking>(x => x.ReservationId);
            e.HasQueryFilter(QueryFilters.Tenant, x => IsSuperAdmin || x.CompanyId == TenantId);
        });

        // ---------- Infraestructura e historial ----------
        b.Entity<NotificationTemplate>(e => { e.ToTable("NotificationTemplate"); e.HasKey(x => x.NotificationTemplateId); });
        b.Entity<Notification>(e =>
        {
            e.ToTable("Notification");
            e.HasKey(x => x.NotificationId);
            e.HasOne(x => x.Reservation).WithMany().HasForeignKey(x => x.ReservationId);
            e.HasOne(x => x.NotificationTemplate).WithMany().HasForeignKey(x => x.NotificationTemplateId);
            e.HasQueryFilter(QueryFilters.Tenant, x => IsSuperAdmin || Reservations.Any(r => r.ReservationId == x.ReservationId));
        });
        b.Entity<AuditLog>(e =>
        {
            e.ToTable("AuditLog");
            e.HasKey(x => x.AuditLogId);
            e.HasQueryFilter(QueryFilters.Tenant, x => IsSuperAdmin || x.CompanyId == TenantId);
        });
        b.Entity<FileAttachment>(e =>
        {
            e.ToTable("FileAttachment");
            e.HasKey(x => x.FileAttachmentId);
            e.HasOne<Reservation>().WithMany().HasForeignKey(x => x.ReservationId);
            e.HasOne<Participant>().WithMany().HasForeignKey(x => x.ParticipantId);
            e.HasOne<Tour>().WithMany().HasForeignKey(x => x.TourId);
            e.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId);
            SoftDelete(e);
        });
        b.Entity<ReservationStatusHistory>(e =>
        {
            e.ToTable("ReservationStatusHistory");
            e.HasKey(x => x.ReservationStatusHistoryId);
            e.HasOne<Reservation>().WithMany().HasForeignKey(x => x.ReservationId);
            e.HasQueryFilter(QueryFilters.Tenant, x => IsSuperAdmin || Reservations.Any(r => r.ReservationId == x.ReservationId));
        });
        b.Entity<PriceHistory>(e =>
        {
            e.ToTable("PriceHistory");
            e.HasKey(x => x.PriceHistoryId);
            e.HasOne<TourSchedule>().WithMany().HasForeignKey(x => x.TourScheduleId);
            e.HasQueryFilter(QueryFilters.Tenant, x => IsSuperAdmin || TourSchedules.Any(s => s.TourScheduleId == x.TourScheduleId));
        });

        // Los Id son UUID generados por la aplicación (spec 10.4).
        foreach (var entity in b.Model.GetEntityTypes())
            foreach (var key in entity.GetKeys())
                foreach (var prop in key.Properties.Where(p => p.ClrType == typeof(Guid)))
                    prop.ValueGenerated = Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.Never;
    }

    private static void Catalog<T>(ModelBuilder b, string table) where T : CatalogEntity =>
        b.Entity<T>(e =>
        {
            e.ToTable(table);
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName(table + "Id");
        });

    private static void SoftDelete<T>(EntityTypeBuilder<T> e) where T : class, ISoftDeletable =>
        e.HasQueryFilter(QueryFilters.SoftDelete, x => x.DeletedAt == null);

    // ---------- Auditoría al guardar ----------

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        ApplyAuditRules();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ApplyAuditRules();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    /// <summary>Columnas que nunca se copian a AuditLog: secretos y los datos del cliente que manda una web.</summary>
    private static readonly HashSet<string> SecretColumns = [nameof(User.PasswordHash), nameof(WebsiteConnection.KeyHash), nameof(WebsiteBooking.Payload)];

    private void ApplyAuditRules()
    {
        ChangeTracker.DetectChanges();
        var now = clock.UtcNow;
        var actor = currentUser.UserId ?? SystemUserId;
        var logs = new List<AuditLog>();

        foreach (var entry in ChangeTracker.Entries().ToList())
        {
            if (entry.State is EntityState.Detached or EntityState.Unchanged)
                continue;

            if (entry.State == EntityState.Deleted && entry.Entity is ISoftDeletable soft)
            {
                // Spec 10.7: nunca se borra físicamente.
                entry.State = EntityState.Modified;
                soft.DeletedAt = now;
                soft.DeletedBy = actor;
            }

            if (entry.Entity is IAuditable audited)
            {
                if (entry.State == EntityState.Added)
                {
                    audited.CreatedAt = now;
                    audited.CreatedBy = actor;
                }
                else if (entry.State == EntityState.Modified)
                {
                    audited.UpdatedAt = now;
                    audited.UpdatedBy = actor;
                }
            }

            if (entry.Entity is AuditLog or RolePermission)
                continue;

            logs.Add(BuildLog(entry, now));
        }

        if (logs.Count > 0)
            AuditLogs.AddRange(logs);
    }

    private AuditLog BuildLog(EntityEntry entry, DateTime now)
    {
        var isSoftDelete = entry.Entity is ISoftDeletable { DeletedAt: not null }
            && entry.State == EntityState.Modified
            && entry.Property(nameof(ISoftDeletable.DeletedAt)).IsModified;

        var action = entry.State switch
        {
            EntityState.Added => "CREATE",
            EntityState.Deleted => "DELETE",
            _ when isSoftDelete => "DELETE",
            _ => "UPDATE",
        };

        Dictionary<string, object?>? previous = null, current = null;
        foreach (var p in entry.Properties)
        {
            var name = p.Metadata.Name;
            if (SecretColumns.Contains(name))
            {
                if (entry.State != EntityState.Added && p.IsModified)
                    (current ??= [])[name] = "(changed)";
                continue;
            }
            if (entry.State == EntityState.Added)
                (current ??= [])[name] = p.CurrentValue;
            else if (entry.State == EntityState.Deleted)
                (previous ??= [])[name] = p.OriginalValue;
            else if (p.IsModified && !Equals(p.OriginalValue, p.CurrentValue))
            {
                (previous ??= [])[name] = p.OriginalValue;
                (current ??= [])[name] = p.CurrentValue;
            }
        }

        var key = entry.Metadata.FindPrimaryKey()!.Properties.Select(p => entry.Property(p.Name).CurrentValue?.ToString());
        return new AuditLog
        {
            AuditLogId = Guid.CreateVersion7(),
            UserId = currentUser.UserId,
            CompanyId = currentUser.CompanyId,
            BranchId = currentUser.BranchId,
            OccurredAt = now,
            Action = action,
            EntityName = entry.Metadata.ClrType.Name,
            RecordId = string.Join(",", key),
            PreviousValues = previous is null ? null : JsonSerializer.Serialize(previous),
            NewValues = current is null ? null : JsonSerializer.Serialize(current),
            IpAddress = requestInfo.IpAddress,
            UserAgent = Truncate(requestInfo.UserAgent, 500),
            CorrelationId = requestInfo.CorrelationId,
            ActorType = currentUser.IsIntegration ? "INTEGRATION" : currentUser.UserId is null ? "SYSTEM" : "USER",
            CreatedAt = now,
            CreatedBy = currentUser.UserId ?? SystemUserId,
        };
    }

    private static string? Truncate(string? value, int max) => value is null || value.Length <= max ? value : value[..max];
}
