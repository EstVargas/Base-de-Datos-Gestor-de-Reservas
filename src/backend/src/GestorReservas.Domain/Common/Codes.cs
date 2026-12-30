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

    /// <summary>
    /// Estados propios de la alianza, además de ACTIVE, SUSPENDED y FINISHED. La operadora la propone (PENDING) y solo
    /// el administrador de la reservante la acepta (ACTIVE) o la rechaza (REJECTED).
    /// </summary>
    public static class Alliance
    {
        public const string Pending = "PENDING";
        public const string Rejected = "REJECTED";
        /// <summary>Estados que solo alcanza una alianza aceptada. Solo estos dejan que una empresa vea datos de la otra.</summary>
        public static readonly string[] Accepted = [Status.Active, Status.Suspended, Status.Finished];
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

    /// <summary>Quién cobra al cliente (ver PaymentRules).</summary>
    public static class PaymentMode
    {
        public const string FullAtTour = "FULL_AT_TOUR";
        public const string CommissionPrepaid = "COMMISSION_PREPAID";
        public const string Credit = "CREDIT";
        public static readonly string[] All = [FullAtTour, CommissionPrepaid, Credit];
    }

    /// <summary>Cómo pagan los clientes de una web conectada (bloque 12).</summary>
    public static class WebsitePayment
    {
        /// <summary>El cliente ya le pagó todo a la operadora en su web. La reserva es directa y su balance queda en 0.</summary>
        public const string PaidOnline = "PAID_ONLINE";
        public static readonly string[] ForOperator = [PaymentMode.FullAtTour, PaidOnline];
        public static readonly string[] ForReservant = PaymentMode.All;
    }

    public static class WebBooking
    {
        public const string Review = "REVIEW";
        public const string Created = "CREATED";
        public const string Discarded = "DISCARDED";
        public static readonly string[] All = [Review, Created, Discarded];
    }

    public static class SettlementStatus
    {
        public const string Proposed = "PROPOSED";
        public const string Accepted = "ACCEPTED";
        public const string Paid = "PAID";
        public const string Rejected = "REJECTED";
    }

    public static class CurrencyMode
    {
        public const string Fixed = "FIXED";
        public const string ExchangeRate = "EXCHANGE_RATE";
        public static readonly string[] All = [Fixed, ExchangeRate];
    }

    public static class SettlementPeriod
    {
        public const string Weekly = "WEEKLY";
        public const string Biweekly = "BIWEEKLY";
        public const string Monthly = "MONTHLY";
        public static readonly string[] All = [Weekly, Biweekly, Monthly];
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
    /// <summary>Manejar la lista de lo que incluyen los tours y marcar lo que incluye cada uno (bloque 10).</summary>
    public const string TourIncludes = "tour.includes";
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
