namespace GestorReservas.Domain.Common;

/// <summary>Códigos de catálogo sembrados por database/seed/01_Catalogos.sql. El código nunca depende de los Id.</summary>
public static class Codes
{
    public static class Status
    {
        public const string Active = "ACTIVE";
        public const string Inactive = "INACTIVE";
        public const string Suspended = "SUSPENDED";
        public const string Blocked = "BLOCKED";
        public const string Finished = "FINISHED";
    }

    public static class Reservation
    {
        public const string Requested = "REQUESTED";
        public const string Confirmed = "CONFIRMED";
        public const string Rejected = "REJECTED";
        public const string Cancelled = "CANCELLED";
        public const string Completed = "COMPLETED";
        public const string NoShow = "NO_SHOW";
    }

    /// <summary>Dónde se recoge al cliente (bloque 9).</summary>
    public static class Pickup
    {
        public const string Branch = "BRANCH";
        public const string Custom = "CUSTOM";
        public const string OwnWay = "OWN_WAY";
        public static readonly string[] All = [Branch, Custom, OwnWay];
    }

    /// <summary>Lo que incluye un tour (tabla TourFeature). PICKUP activa el pick up al reservar.</summary>
    public static class TourFeature
    {
        public const string Pickup = "PICKUP";
        /// <summary>Característica propia de la operadora; su nombre va en Name.</summary>
        public const string Custom = "CUSTOM";
        public static readonly string[] All = [Pickup, "TRANSPORT", "FOOD", "DRINKS", "EQUIPMENT", "GUIDE", "ENTRANCE_FEES", "INSURANCE", "PHOTOS"];
    }

    public static class CompanyType
    {
        public const string Operator = "OPERATOR";
        public const string Reservant = "RESERVANT";
    }

    public static class Role
    {
        public const string SuperAdmin = "SUPER_ADMIN";
        public const string CompanyAdmin = "COMPANY_ADMIN";
        public const string Operator = "OPERATOR";
        public const string ReservantAgent = "RESERVANT_AGENT";
    }
}

/// <summary>Permisos del spec 3.2 (modulo.accion). Deben coincidir con database/seed/01_Catalogos.sql.</summary>
public static class Permissions
{
    public const string CompanyView = "company.view";
    public const string CompanyCreate = "company.create";
    public const string CompanyUpdate = "company.update";
    public const string CompanyDisable = "company.disable";
    public const string UserView = "user.view";
    public const string UserCreate = "user.create";
    public const string UserUpdate = "user.update";
    public const string UserDisable = "user.disable";
    public const string UserResetPassword = "user.resetPassword";
    public const string UserAssignRole = "user.assignRole";
    public const string RoleView = "role.view";
    public const string PermissionView = "permission.view";
    public const string PermissionAssign = "permission.assign";
    public const string TourView = "tour.view";
    public const string TourCreate = "tour.create";
    public const string TourUpdate = "tour.update";
    public const string TourDelete = "tour.delete";
    public const string TourPublish = "tour.publish";
    public const string TourArchive = "tour.archive";
    public const string ScheduleView = "schedule.view";
    public const string ScheduleCreate = "schedule.create";
    public const string ScheduleUpdate = "schedule.update";
    public const string ScheduleDelete = "schedule.delete";
    public const string ScheduleBlock = "schedule.block";
    public const string ScheduleUnblock = "schedule.unblock";
    public const string ReservationView = "reservation.view";
    public const string ReservationCreate = "reservation.create";
    public const string ReservationUpdate = "reservation.update";
    public const string ReservationCancel = "reservation.cancel";
    public const string ReservationConfirm = "reservation.confirm";
    public const string ReservationReject = "reservation.reject";
    public const string ReservationComplete = "reservation.complete";
    public const string ReservationNoshow = "reservation.noshow";
    public const string ParticipantView = "participant.view";
    public const string ParticipantCreate = "participant.create";
    public const string ParticipantUpdate = "participant.update";
    public const string ParticipantDelete = "participant.delete";
    public const string CommissionView = "commission.view";
    public const string CommissionCreate = "commission.create";
    public const string CommissionUpdate = "commission.update";
    public const string CommissionHistory = "commission.history";
    public const string ReportDashboard = "report.dashboard";
    public const string ReportSales = "report.sales";
    public const string ReportReservations = "report.reservations";
    public const string ReportCommissions = "report.commissions";
    public const string ReportExport = "report.export";
    public const string AuditView = "audit.view";
    public const string AuditExport = "audit.export";
    public const string SettingsGeneral = "settings.general";
    public const string SettingsNotifications = "settings.notifications";
    public const string SettingsIntegrations = "settings.integrations";
}
