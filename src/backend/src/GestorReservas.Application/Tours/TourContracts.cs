namespace GestorReservas.Application.Tours;

/// <summary>OffersPickup: el tour incluye pick up. NULL al editar deja lo que tiene; al crear es false.</summary>
public sealed record TourRequest(
    Guid? OperatorCompanyId, string Code, string Name, string? Description, int DurationMinutes,
    string? Restrictions, string? Recommendations, bool? OffersPickup = null);

public sealed record ScheduleDays(bool Monday, bool Tuesday, bool Wednesday, bool Thursday, bool Friday, bool Saturday, bool Sunday)
{
    public bool Any => Monday || Tuesday || Wednesday || Thursday || Friday || Saturday || Sunday;
}

/// <summary>StartTime en formato HH:mm, hora local de la operadora.</summary>
public sealed record ScheduleRequest(string StartTime, int Capacity, decimal Price, string CurrencyCode, ScheduleDays Days, string? PriceChangeReason = null);

public sealed record ScheduleDto(
    Guid TourScheduleId, Guid TourId, string StartTime, int Capacity, decimal Price, string CurrencyCode, string Status, ScheduleDays Days);

/// <summary>OffersPickup: al reservar se pide dónde recoger al cliente. OperatorAddress es el punto de encuentro.</summary>
public sealed record TourDto(
    Guid TourId, Guid OperatorCompanyId, string OperatorName, string TimeZoneId, string Code, string Name, string? Description,
    int DurationMinutes, string? Restrictions, string? Recommendations, string Status, IReadOnlyList<ScheduleDto> Schedules,
    bool OffersPickup, string? OperatorAddress,
    CancellationPolicyDto CancellationPolicy);

/// <summary>Cancelar con MinHoursBefore horas o más de anticipación cobra PenaltyPercent del total.</summary>
public sealed record CancellationRuleDto(int MinHoursBefore, decimal PenaltyPercent);

/// <summary>Política de cancelación del tour. Se copia en cada reserva al reservar.</summary>
public sealed record CancellationPolicyDto(decimal NoShowPenaltyPercent, IReadOnlyList<CancellationRuleDto> Rules);

public sealed record TourSummary(Guid TourId, Guid OperatorCompanyId, string OperatorName, string Code, string Name, int DurationMinutes, string Status);

public sealed record CalendarExceptionRequest(DateOnly Date, string Type, string? Reason);
public sealed record CalendarExceptionDto(Guid OperationCalendarExceptionId, DateOnly Date, string Type, string? Reason);

public sealed record PriceHistoryDto(decimal? PreviousPrice, decimal NewPrice, string CurrencyCode, DateTime EffectiveFrom, Guid ChangedBy, string? Reason);

/// <summary>Cupos de un horario en una fecha. Bookable dice si el usuario actual puede reservarlo; Reason explica por qué no.</summary>
public sealed record AvailabilityDto(
    Guid TourScheduleId, DateOnly Date, string StartTime, int Capacity, int Held, int Available,
    decimal Price, string CurrencyCode, bool Bookable, string? Reason);
