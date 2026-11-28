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

/// <summary>Permisos del spec 3.2 (modulo.accion).</summary>
public static class Permissions
{
    public const string CompanyView = "company.view";
    public const string CompanyCreate = "company.create";
    public const string CompanyUpdate = "company.update";
    public const string CompanyDisable = "company.disable";
    public const string UserView = "user.view";
    public const string UserCreate = "user.create";
    public const string UserUpdate = "user.update";
    public const string AuditView = "audit.view";
}
