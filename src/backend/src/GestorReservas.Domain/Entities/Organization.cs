using GestorReservas.Domain.Common;

namespace GestorReservas.Domain.Entities;

public class Company : SoftDeletableEntity
{
    public Guid CompanyId { get; set; }
    public Guid CompanyTypeId { get; set; }
    public Guid CompanyStatusId { get; set; }
    public string Code { get; set; } = "";
    public string LegalName { get; set; } = "";
    public string CommercialName { get; set; } = "";
    public string? TaxIdentification { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? Address { get; set; }
    public string CountryCode { get; set; } = "";
    public string CurrencyCode { get; set; } = "";
    public string TimeZoneId { get; set; } = "";

    public CompanyType? CompanyType { get; set; }
    public CompanyStatus? CompanyStatus { get; set; }
    public ICollection<Branch> Branches { get; set; } = [];
}

public class Branch : SoftDeletableEntity
{
    public Guid BranchId { get; set; }
    public Guid CompanyId { get; set; }
    public Guid BranchStatusId { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? Address { get; set; }
    public string CountryCode { get; set; } = "";
    public string TimeZoneId { get; set; } = "";

    public Company? Company { get; set; }
    public BranchStatus? BranchStatus { get; set; }
}

public class Alliance : SoftDeletableEntity
{
    public Guid AllianceId { get; set; }
    public Guid OperatorCompanyId { get; set; }
    public Guid ReservantCompanyId { get; set; }
    public Guid AllianceStatusId { get; set; }
    /// <summary>PERCENTAGE o FIXED.</summary>
    public string CommissionType { get; set; } = "";
    public decimal CommissionValue { get; set; }
    public string CurrencyCode { get; set; } = "";
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public string? Notes { get; set; }

    public Company? OperatorCompany { get; set; }
    public Company? ReservantCompany { get; set; }
    public AllianceStatus? AllianceStatus { get; set; }
}
