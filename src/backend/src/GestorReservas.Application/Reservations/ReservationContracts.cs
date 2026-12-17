namespace GestorReservas.Application.Reservations;

public sealed record ParticipantRequest(string FirstName, string LastName, string? Email, string? Phone, string? Notes);

/// <summary>
/// Dónde recoger al cliente (bloque 9). Type: BRANCH (la dirección de la sucursal, "donde siempre"), CUSTOM (Address
/// obligatoria) u OWN_WAY (llega por su cuenta a la oficina de la operadora). Si el tour no incluye pick up, siempre es OWN_WAY.
/// </summary>
public sealed record PickupRequest(string? Type, string? Address, string? Notes);

/// <summary>NumberOfParticipants sale de la lista de participantes, así siempre coinciden (spec 2.7).</summary>
public sealed record CreateReservationRequest(
    Guid TourScheduleId, DateOnly TourDate, Guid? BranchId, IReadOnlyList<ParticipantRequest> Participants, PickupRequest? Pickup = null);

/// <summary>Solo se puede cambiar a otro horario del mismo tour (spec 2.6: una reserva, un tour). Pickup NULL deja el que tiene.</summary>
public sealed record UpdateReservationRequest(
    Guid TourScheduleId, DateOnly TourDate, IReadOnlyList<ParticipantRequest> Participants, PickupRequest? Pickup = null);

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

public sealed record ReservationSummary(
    Guid ReservationId, string Status, DateOnly TourDate, string StartTime, Guid TourId, string TourName,
    string OperatorName, string ReservantName, string BranchName, int NumberOfParticipants,
    decimal TotalPrice, string CurrencyCode, DateTime CreatedAt, PickupDto Pickup);

public sealed record ReservationDto(
    Guid ReservationId, string Status, Guid AllianceId,
    Guid TourId, string TourName, Guid TourScheduleId, DateOnly TourDate, string StartTime, string TimeZoneId,
    Guid OperatorCompanyId, string OperatorName, Guid ReservantCompanyId, string ReservantName, Guid BranchId, string BranchName,
    int NumberOfParticipants, decimal UnitPrice, decimal TotalPrice, string CurrencyCode,
    string CommissionType, decimal CommissionValue, decimal CommissionAmount, string CommissionCurrencyCode,
    DateTime? ConfirmationDate, DateTime? CancellationDate, string? CancellationReason, DateTime CreatedAt,
    bool CanModify, IReadOnlyList<ParticipantDto> Participants, IReadOnlyList<StatusHistoryDto> History,
    PickupDto Pickup, bool OffersPickup, string? OperatorAddress, string? BranchAddress);
