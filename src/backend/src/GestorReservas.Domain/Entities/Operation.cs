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

    public Company? OperatorCompany { get; set; }
    public TourStatus? TourStatus { get; set; }
    public ICollection<TourSchedule> Schedules { get; set; } = [];
    public ICollection<TourFeature> Features { get; set; } = [];
}

/// <summary>Algo que incluye el tour: pick up, transporte, alimentación, equipo... (bloque 9).</summary>
public class TourFeature : SoftDeletableEntity
{
    public Guid TourFeatureId { get; set; }
    public Guid TourId { get; set; }
    public string Code { get; set; } = "";
    /// <summary>Solo en características propias (Code = CUSTOM), por ejemplo "Kayak".</summary>
    public string? Name { get; set; }
    public string? Details { get; set; }

    public Tour? Tour { get; set; }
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
    public Guid AllianceId { get; set; }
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

    public Alliance? Alliance { get; set; }
    public Branch? Branch { get; set; }
    public TourSchedule? TourSchedule { get; set; }
    public ReservationStatus? ReservationStatus { get; set; }
    public ICollection<Participant> Participants { get; set; } = [];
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
