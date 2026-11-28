namespace GestorReservas.Application.Reservations;

public sealed record ParticipantRequest(string FirstName, string LastName, string? Email, string? Phone, string? Notes);

/// <summary>NumberOfParticipants sale de la lista de participantes, así siempre coinciden (spec 2.7).</summary>
public sealed record CreateReservationRequest(Guid TourScheduleId, DateOnly TourDate, Guid? BranchId, IReadOnlyList<ParticipantRequest> Participants);

/// <summary>Solo se puede cambiar a otro horario del mismo tour (spec 2.6: una reserva, un tour).</summary>
public sealed record UpdateReservationRequest(Guid TourScheduleId, DateOnly TourDate, IReadOnlyList<ParticipantRequest> Participants);

public sealed record ReasonRequest(string? Reason);

public sealed record ParticipantDto(Guid ParticipantId, string FirstName, string LastName, string? Email, string? Phone, string? Notes);

public sealed record StatusHistoryDto(string? PreviousStatus, string NewStatus, DateTime ChangedAt, Guid ChangedBy, string? Notes);

public sealed record ReservationSummary(
    Guid ReservationId, string Status, DateOnly TourDate, string StartTime, Guid TourId, string TourName,
    string OperatorName, string ReservantName, string BranchName, int NumberOfParticipants,
    decimal TotalPrice, string CurrencyCode, DateTime CreatedAt);

public sealed record ReservationDto(
    Guid ReservationId, string Status, Guid AllianceId,
    Guid TourId, string TourName, Guid TourScheduleId, DateOnly TourDate, string StartTime, string TimeZoneId,
    Guid OperatorCompanyId, string OperatorName, Guid ReservantCompanyId, string ReservantName, Guid BranchId, string BranchName,
    int NumberOfParticipants, decimal UnitPrice, decimal TotalPrice, string CurrencyCode,
    string CommissionType, decimal CommissionValue, decimal CommissionAmount, string CommissionCurrencyCode,
    DateTime? ConfirmationDate, DateTime? CancellationDate, string? CancellationReason, DateTime CreatedAt,
    bool CanModify, IReadOnlyList<ParticipantDto> Participants, IReadOnlyList<StatusHistoryDto> History);
