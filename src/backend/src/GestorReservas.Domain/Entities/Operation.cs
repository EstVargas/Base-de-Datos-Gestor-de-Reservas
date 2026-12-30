using GestorReservas.Domain.Common;

namespace GestorReservas.Domain.Entities;

public class Tour : SoftDeletableEntity
{
    public Guid TourId { get; set; }
    public Guid OperatorCompanyId { get; set; }
    public Guid TourStatusId { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public int DurationMinutes { get; set; }
    public string? Restrictions { get; set; }
    public string? Recommendations { get; set; }
    /// <summary>Bloque 9: el tour incluye pick up; al reservar se elige dónde recoger al cliente.</summary>
    public bool OffersPickup { get; set; }
    /// <summary>Porcentaje del total que se cobra si el cliente no se presenta.</summary>
    public decimal NoShowPenaltyPercent { get; set; } = 100;

    public Company? OperatorCompany { get; set; }
    public TourStatus? TourStatus { get; set; }
    public ICollection<TourSchedule> Schedules { get; set; } = [];
    public ICollection<TourInclusion> Inclusions { get; set; } = [];
    public ICollection<TourCancellationRule> CancellationRules { get; set; } = [];
}

/// <summary>Una regla de la política de cancelación: cancelar con MinHoursBefore horas o más cobra PenaltyPercent.</summary>
public class TourCancellationRule : SoftDeletableEntity
{
    public Guid TourCancellationRuleId { get; set; }
    public Guid TourId { get; set; }
    public int MinHoursBefore { get; set; }
    public decimal PenaltyPercent { get; set; }

    public Tour? Tour { get; set; }
}


/// <summary>Algo de la lista de una operadora que pueden incluir sus tours, por ejemplo "Guía" o "Binoculares" (bloque 10).</summary>
public class InclusionItem : SoftDeletableEntity
{
    public Guid InclusionItemId { get; set; }
    public Guid CompanyId { get; set; }
    public string Name { get; set; } = "";
}

/// <summary>Lo que incluye un tour, de la lista de su operadora. Details es opcional, por ejemplo "8 unidades".</summary>
public class TourInclusion : SoftDeletableEntity
{
    public Guid TourInclusionId { get; set; }
    public Guid TourId { get; set; }
    public Guid InclusionItemId { get; set; }
    public string? Details { get; set; }

    public Tour? Tour { get; set; }
    public InclusionItem? InclusionItem { get; set; }
}

public class TourSchedule : SoftDeletableEntity
{
    public Guid TourScheduleId { get; set; }
    public Guid TourId { get; set; }
    public Guid ScheduleStatusId { get; set; }
    public TimeOnly StartTime { get; set; }
    public int Capacity { get; set; }
    public string CurrencyCode { get; set; } = "";
    public decimal CurrentPrice { get; set; }

    public Tour? Tour { get; set; }
    public ScheduleStatus? ScheduleStatus { get; set; }
    public OperationCalendar? OperationCalendar { get; set; }
}

/// <summary>Días de la semana en que opera un horario (1:1 con TourSchedule).</summary>
public class OperationCalendar : SoftDeletableEntity
{
    public Guid OperationCalendarId { get; set; }
    public Guid TourScheduleId { get; set; }
    public bool Monday { get; set; }
    public bool Tuesday { get; set; }
    public bool Wednesday { get; set; }
    public bool Thursday { get; set; }
    public bool Friday { get; set; }
    public bool Saturday { get; set; }
    public bool Sunday { get; set; }

    public TourSchedule? TourSchedule { get; set; }
    public ICollection<OperationCalendarException> Exceptions { get; set; } = [];
}

public class OperationCalendarException : SoftDeletableEntity
{
    public Guid OperationCalendarExceptionId { get; set; }
    public Guid OperationCalendarId { get; set; }
    public DateOnly Date { get; set; }
    /// <summary>BLOCKED, HOLIDAY o SUSPENDED.</summary>
    public string Type { get; set; } = "";
    public string? Reason { get; set; }

    public OperationCalendar? OperationCalendar { get; set; }
}

public class Reservation : SoftDeletableEntity
{
    public Guid ReservationId { get; set; }
    /// <summary>Null = reserva directa de la operadora (bloque 11): sin reservante ni comisión, y Branch es de la operadora.</summary>
    public Guid? AllianceId { get; set; }
    public Guid BranchId { get; set; }
    public Guid TourScheduleId { get; set; }
    public DateOnly TourDate { get; set; }
    public string TimeZoneId { get; set; } = "";
    public Guid ReservationStatusId { get; set; }
    public int NumberOfParticipants { get; set; }
    public decimal PriceSnapshot { get; set; }
    public string CurrencyCode { get; set; } = "";
    public string CommissionTypeSnapshot { get; set; } = "";
    public decimal CommissionValueSnapshot { get; set; }
    public decimal CommissionAmountSnapshot { get; set; }
    public string CommissionCurrencyCode { get; set; } = "";
    public DateTime? ConfirmationDate { get; set; }
    public DateTime? CancellationDate { get; set; }
    public string? CancellationReason { get; set; }
    /// <summary>BRANCH, CUSTOM u OWN_WAY (Codes.Pickup). NULL en reservas anteriores al bloque 9.</summary>
    public string? PickupType { get; set; }
    /// <summary>Copia de la dirección al reservar.</summary>
    public string? PickupAddress { get; set; }
    public string? PickupNotes { get; set; }
    /// <summary>Hora local del pick up, la pone la operadora al confirmar.</summary>
    public TimeOnly? PickupTime { get; set; }
    /// <summary>FULL_AT_TOUR, COMMISSION_PREPAID o CREDIT (ver PaymentRules).</summary>
    public string PaymentMode { get; set; } = "FULL_AT_TOUR";
    /// <summary>Política de cancelación del tour copiada al reservar (JSON, ver CancellationPolicy).</summary>
    public string? CancellationPolicySnapshot { get; set; }
    /// <summary>Porcentaje cobrado al cancelar o no presentarse.</summary>
    public decimal? PenaltyPercent { get; set; }
    /// <summary>Lo que el cliente paga al final: el total si se completó, el cargo si canceló o no llegó. Null mientras no termina.</summary>
    public decimal? ChargedAmount { get; set; }
    public string? ChargeAdjustmentReason { get; set; }
    /// <summary>Comisión final fijada por un administrador. Null = proporcional a lo cobrado.</summary>
    public decimal? CommissionOverride { get; set; }
    /// <summary>Moneda en que se liquida (la de la alianza al reservar). Null en reservas anteriores = CurrencyCode.</summary>
    public string? SettlementCurrencyCode { get; set; }
    /// <summary>Unidades de SettlementCurrencyCode por 1 unidad de CurrencyCode, copiado al reservar.</summary>
    public decimal? ExchangeRateSnapshot { get; set; }
    public Guid? SettlementId { get; set; }

    public Alliance? Alliance { get; set; }
    public Settlement? Settlement { get; set; }
    public Branch? Branch { get; set; }
    public TourSchedule? TourSchedule { get; set; }
    public ReservationStatus? ReservationStatus { get; set; }
    public ICollection<Participant> Participants { get; set; } = [];
    /// <summary>De qué web llegó. Null si se reservó en el sistema, o si la web es de otra empresa.</summary>
    public WebsiteBooking? WebsiteBooking { get; set; }
}

public class Participant : SoftDeletableEntity
{
    public Guid ParticipantId { get; set; }
    public Guid ReservationId { get; set; }
    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? Notes { get; set; }

    public Reservation? Reservation { get; set; }
}
