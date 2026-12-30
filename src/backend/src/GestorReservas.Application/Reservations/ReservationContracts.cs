namespace GestorReservas.Application.Reservations;

public sealed record ParticipantRequest(string FirstName, string LastName, string? Email, string? Phone, string? Notes);

/// <summary>
/// Dónde recoger al cliente (bloque 9). Type: BRANCH (la dirección de la sucursal, "donde siempre"), CUSTOM (Address
/// obligatoria) u OWN_WAY (llega por su cuenta a la oficina de la operadora). Si el tour no incluye pick up, siempre es OWN_WAY.
/// </summary>
public sealed record PickupRequest(string? Type, string? Address, string? Notes);

/// <summary>NumberOfParticipants sale de la lista de participantes, así siempre coinciden (spec 2.7).</summary>
/// <param name="BranchId">
/// Sucursal que reserva. Si es de la operadora del tour, la reserva es directa (walk-in). La operadora también puede usar
/// la sucursal de una empresa aliada: la reserva queda a nombre de esa empresa, con las condiciones de su alianza.
/// </param>
/// <param name="PaymentMode">FULL_AT_TOUR (por defecto), COMMISSION_PREPAID o CREDIT. Una directa siempre es FULL_AT_TOUR.</param>
/// <param name="PickupTime">HH:mm. Obligatoria si reserva la operadora y hay que recoger al cliente, porque queda confirmada.</param>
public sealed record CreateReservationRequest(
    Guid TourScheduleId, DateOnly TourDate, Guid? BranchId, IReadOnlyList<ParticipantRequest> Participants, string? PaymentMode = null,
    PickupRequest? Pickup = null, string? PickupTime = null);

public sealed record BookingBranchDto(Guid BranchId, string Name, string? Address);

/// <summary>Una empresa a nombre de la que la operadora puede reservar, con la alianza vigente en la fecha del tour.</summary>
public sealed record BookingPartnerDto(Guid AllianceId, Guid CompanyId, string CompanyName, IReadOnlyList<BookingBranchDto> Branches);

/// <summary>Para quién puede reservar la operadora: sus propias sucursales (reserva directa) y sus empresas aliadas.</summary>
public sealed record BookingPartiesDto(IReadOnlyList<BookingBranchDto> OwnBranches, IReadOnlyList<BookingPartnerDto> Partners);

/// <summary>Solo se puede cambiar a otro horario del mismo tour (spec 2.6: una reserva, un tour). Pickup NULL deja el que tiene.</summary>
/// <param name="PaymentMode">Null deja la modalidad como está.</param>
public sealed record UpdateReservationRequest(
    Guid TourScheduleId, DateOnly TourDate, IReadOnlyList<ParticipantRequest> Participants, string? PaymentMode = null,
    PickupRequest? Pickup = null);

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
/// AllianceCurrencyCode por 1 unidad de CurrencyCode (1 si es la misma moneda). En una reserva directa AllianceId es null
/// y la comisión es 0.
/// </summary>
public sealed record BookingTermsDto(
    Guid? AllianceId, decimal UnitPrice, string CurrencyCode,
    string CommissionType, decimal CommissionValue, string CommissionCurrencyCode, bool TourSpecificCommission,
    IReadOnlyList<string> AllowedPaymentModes,
    decimal ExchangeRate,
    bool CreditEnabled, decimal? CreditLimit, decimal CreditUsed, decimal? CreditAvailable, string AllianceCurrencyCode,
    CancellationPolicyInfo CancellationPolicy);

/// <summary>
/// Pago de la reserva. DueAtTour: el balance que la operadora le cobra al cliente (total menos comisión si la reservante
/// ya la cobró); cuando la reserva termina, lo que cobró según el cargo final. Los montos finales (Charged...) se llenan
/// cuando la reserva termina (completada, no-show, cancelada o rechazada).
/// </summary>
public sealed record ReservationPaymentDto(
    string PaymentMode, decimal DueAtTour, CancellationPolicyInfo CancellationPolicy,
    decimal? PenaltyPercent, decimal? ChargedAmount, string? ChargeAdjustmentReason,
    decimal? FinalCommission, bool CommissionOverridden, decimal? OperatorOwes, decimal? ReservantOwes,
    Guid? SettlementId, string? SettlementStatus, bool CanAdjustCharge);

/// <summary>PickupTime en HH:mm, hora local. Obligatoria al confirmar si hay que recoger al cliente.</summary>
public sealed record ConfirmRequest(string? PickupTime);

public sealed record PickupTimeRequest(string? PickupTime);

/// <summary>
/// Pick up de una reserva. Type NULL en reservas anteriores al bloque 9. Address es la dirección donde se recoge,
/// o la de la oficina de la operadora si el cliente llega por su cuenta. Time es la hora que confirmó la operadora.
/// </summary>
public sealed record PickupDto(string? Type, string? Address, string? Notes, string? Time, bool NeedsTime);

public sealed record ReasonRequest(string? Reason);

public sealed record ParticipantDto(Guid ParticipantId, string FirstName, string LastName, string? Email, string? Phone, string? Notes);

public sealed record StatusHistoryDto(string? PreviousStatus, string NewStatus, DateTime ChangedAt, Guid ChangedBy, string? Notes);

/// <summary>Balance: lo que la operadora le cobra al cliente, igual que ReservationPaymentDto.DueAtTour.</summary>
public sealed record ReservationSummary(
    Guid ReservationId, string Status, DateOnly TourDate, string StartTime, Guid TourId, string TourName,
    string OperatorName, string? ReservantName, string BranchName, int NumberOfParticipants,
    decimal TotalPrice, string CurrencyCode, DateTime CreatedAt, PickupDto Pickup, string PaymentMode, decimal Balance,
    string? WebsiteName = null, decimal? PaidOnline = null);

/// <summary>De qué web conectada llegó la reserva. Solo lo ve la empresa dueña de la web.</summary>
/// <param name="PaidOnline">Lo que el cliente ya le pagó a la operadora en su web; está descontado del balance.</param>
/// <summary>El precio actual del tour, cuando la reserva trae otro desde una web y falta confirmarla.</summary>
public sealed record TourPriceDto(decimal UnitPrice, string CurrencyCode);

public sealed record ReservationWebsiteDto(string Name, string Reference, decimal? PaidOnline);

/// <summary>AllianceId, ReservantCompanyId y ReservantName son null en una reserva directa de la operadora.</summary>
/// <param name="CanManage">El usuario es del lado que reservó: puede editarla y cancelarla (la reservante, o la operadora si es directa).</param>
public sealed record ReservationDto(
    Guid ReservationId, string Status, Guid? AllianceId,
    Guid TourId, string TourName, Guid TourScheduleId, DateOnly TourDate, string StartTime, string TimeZoneId,
    Guid OperatorCompanyId, string OperatorName, Guid? ReservantCompanyId, string? ReservantName, Guid BranchId, string BranchName,
    int NumberOfParticipants, decimal UnitPrice, decimal TotalPrice, string CurrencyCode,
    string CommissionType, decimal CommissionValue, decimal CommissionAmount, string CommissionCurrencyCode,
    DateTime? ConfirmationDate, DateTime? CancellationDate, string? CancellationReason, DateTime CreatedAt,
    bool CanModify, IReadOnlyList<ParticipantDto> Participants, IReadOnlyList<StatusHistoryDto> History,
    PickupDto Pickup, bool OffersPickup, string? OperatorAddress, string? BranchAddress, ReservationPaymentDto Payment, bool CanManage,
    ReservationWebsiteDto? Website = null, TourPriceDto? TourPrice = null);
