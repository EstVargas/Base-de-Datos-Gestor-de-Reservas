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
    /// <summary>Si la reservante puede vender a crédito (el cliente le paga a ella y ella liquida después).</summary>
    public bool CreditEnabled { get; set; }
    /// <summary>Máximo pendiente a crédito, en la moneda de la alianza. Null = sin límite.</summary>
    public decimal? CreditLimit { get; set; }
    /// <summary>WEEKLY, BIWEEKLY o MONTHLY: cada cuánto se liquida.</summary>
    public string SettlementPeriod { get; set; } = "MONTHLY";
    /// <summary>FIXED (todo en CurrencyCode) o EXCHANGE_RATE (mezcla con SecondaryCurrencyCode). Solo lo cambia el Super Admin.</summary>
    public string CurrencyMode { get; set; } = "FIXED";
    public string? SecondaryCurrencyCode { get; set; }
    /// <summary>Unidades de CurrencyCode por 1 unidad de SecondaryCurrencyCode.</summary>
    public decimal? ExchangeRate { get; set; }

    public Company? OperatorCompany { get; set; }
    public Company? ReservantCompany { get; set; }
    public AllianceStatus? AllianceStatus { get; set; }
    public ICollection<AllianceTourCommission> TourCommissions { get; set; } = [];
}

/// <summary>Comisión distinta para un tour dentro de una alianza. Si no hay, se usa la de la alianza.</summary>
public class AllianceTourCommission : SoftDeletableEntity
{
    public Guid AllianceTourCommissionId { get; set; }
    public Guid AllianceId { get; set; }
    public Guid TourId { get; set; }
    public string CommissionType { get; set; } = "";
    public decimal CommissionValue { get; set; }

    public Alliance? Alliance { get; set; }
    public Tour? Tour { get; set; }
}

/// <summary>Liquidación entre las dos empresas de una alianza, en una moneda (ver PaymentRules).</summary>
public class Settlement : SoftDeletableEntity
{
    public Guid SettlementId { get; set; }
    public Guid AllianceId { get; set; }
    public string CurrencyCode { get; set; } = "";
    public DateOnly PeriodFrom { get; set; }
    public DateOnly PeriodTo { get; set; }
    /// <summary>PROPOSED, ACCEPTED, PAID o REJECTED.</summary>
    public string Status { get; set; } = "";
    public int ReservationCount { get; set; }
    public decimal TotalCharged { get; set; }
    public decimal TotalCommission { get; set; }
    public decimal OperatorOwes { get; set; }
    public decimal ReservantOwes { get; set; }
    /// <summary>Positivo: la reservante le paga a la operadora. Negativo: al revés.</summary>
    public decimal NetAmount { get; set; }
    public Guid ProposedByCompanyId { get; set; }
    public DateTime? AcceptedAt { get; set; }
    public Guid? AcceptedBy { get; set; }
    public DateTime? PaidAt { get; set; }
    public Guid? PaidBy { get; set; }
    public string? PaymentReference { get; set; }
    public DateTime? RejectedAt { get; set; }
    public Guid? RejectedBy { get; set; }
    public string? RejectionReason { get; set; }
    public string? Notes { get; set; }

    public Alliance? Alliance { get; set; }
}
