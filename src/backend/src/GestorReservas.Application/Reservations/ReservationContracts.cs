namespace GestorReservas.Application.Reservations;

public sealed record ParticipantRequest(string FirstName, string LastName, string? Email, string? Phone, string? Notes);

/// <summary>NumberOfParticipants sale de la lista de participantes, así siempre coinciden (spec 2.7).</summary>
/// <param name="PaymentMode">FULL_AT_TOUR (por defecto), COMMISSION_PREPAID o CREDIT.</param>
public sealed record CreateReservationRequest(
    Guid TourScheduleId, DateOnly TourDate, Guid? BranchId, IReadOnlyList<ParticipantRequest> Participants, string? PaymentMode = null);

/// <summary>Solo se puede cambiar a otro horario del mismo tour (spec 2.6: una reserva, un tour).</summary>
/// <param name="PaymentMode">Null deja la modalidad como está.</param>
public sealed record UpdateReservationRequest(
    Guid TourScheduleId, DateOnly TourDate, IReadOnlyList<ParticipantRequest> Participants, string? PaymentMode = null);

/// <summary>
/// Un administrador de la operadora corrige lo que pagó el cliente (por ejemplo, un cargo de cancelación acordado).
/// Commission: comisión final para la reservante (0 = sin comisión). Null = proporcional al monto.
/// </summary>
public sealed record ChargeRequest(decimal Amount, string? Reason, decimal? Commission = null);

public sealed record CancellationRuleInfo(int MinHoursBefore, decimal PenaltyPercent);
public sealed record CancellationPolicyInfo(decimal NoShowPenaltyPercent, IReadOnlyList<CancellationRuleInfo> Rules);

/// <summary>
/// Condiciones de la alianza para reservar un horario: comisión que aplica (la del tour o la general), crédito y
/// política de cancelación. CreditAvailable es null si la alianza no tiene límite. ExchangeRate: unidades de
/// AllianceCurrencyCode por 1 unidad de CurrencyCode (1 si es la misma moneda).
/// </summary>
public sealed record BookingTermsDto(
    Guid AllianceId, decimal UnitPrice, string CurrencyCode,
    string CommissionType, decimal CommissionValue, string CommissionCurrencyCode, bool TourSpecificCommission,
    IReadOnlyList<string> AllowedPaymentModes,
    decimal ExchangeRate,
    bool CreditEnabled, decimal? CreditLimit, decimal CreditUsed, decimal? CreditAvailable, string AllianceCurrencyCode,
    CancellationPolicyInfo CancellationPolicy);

/// <summary>
/// Pago de la reserva. DueAtTour: lo que la operadora cobra el día del tour. Los montos finales (Charged...) se llenan
/// cuando la reserva termina (completada, no-show, cancelada o rechazada).
/// </summary>
public sealed record ReservationPaymentDto(
    string PaymentMode, decimal DueAtTour, CancellationPolicyInfo CancellationPolicy,
    decimal? PenaltyPercent, decimal? ChargedAmount, string? ChargeAdjustmentReason,
    decimal? FinalCommission, bool CommissionOverridden, decimal? OperatorOwes, decimal? ReservantOwes,
    Guid? SettlementId, string? SettlementStatus, bool CanAdjustCharge);

public sealed record ReasonRequest(string? Reason);

public sealed record ParticipantDto(Guid ParticipantId, string FirstName, string LastName, string? Email, string? Phone, string? Notes);

public sealed record StatusHistoryDto(string? PreviousStatus, string NewStatus, DateTime ChangedAt, Guid ChangedBy, string? Notes);

public sealed record ReservationSummary(
    Guid ReservationId, string Status, DateOnly TourDate, string StartTime, Guid TourId, string TourName,
    string OperatorName, string ReservantName, string BranchName, int NumberOfParticipants,
    decimal TotalPrice, string CurrencyCode, DateTime CreatedAt, string PaymentMode);

public sealed record ReservationDto(
    Guid ReservationId, string Status, Guid AllianceId,
    Guid TourId, string TourName, Guid TourScheduleId, DateOnly TourDate, string StartTime, string TimeZoneId,
    Guid OperatorCompanyId, string OperatorName, Guid ReservantCompanyId, string ReservantName, Guid BranchId, string BranchName,
    int NumberOfParticipants, decimal UnitPrice, decimal TotalPrice, string CurrencyCode,
    string CommissionType, decimal CommissionValue, decimal CommissionAmount, string CommissionCurrencyCode,
    DateTime? ConfirmationDate, DateTime? CancellationDate, string? CancellationReason, DateTime CreatedAt,
    bool CanModify, IReadOnlyList<ParticipantDto> Participants, IReadOnlyList<StatusHistoryDto> History,
    ReservationPaymentDto Payment);
