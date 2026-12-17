namespace GestorReservas.Application.Tours;

/// <summary>Features: lo que incluye el tour. NULL al editar deja las que tiene.</summary>
public sealed record TourRequest(
    Guid? OperatorCompanyId, string Code, string Name, string? Description, int DurationMinutes,
    string? Restrictions, string? Recommendations, IReadOnlyList<TourFeatureRequest>? Features = null);

/// <summary>
/// Code de Codes.TourFeature (PICKUP, TRANSPORT, FOOD...) o CUSTOM para una propia, con su Name (por ejemplo "Kayak").
/// Details es opcional, por ejemplo "Almuerzo típico".
/// </summary>
public sealed record TourFeatureRequest(string Code, string? Details, string? Name = null);

public sealed record TourFeatureDto(string Code, string? Name, string? Details);

public sealed record ScheduleDays(bool Monday, bool Tuesday, bool Wednesday, bool Thursday, bool Friday, bool Saturday, bool Sunday)
{
    public bool Any => Monday || Tuesday || Wednesday || Thursday || Friday || Saturday || Sunday;
}

/// <summary>StartTime en formato HH:mm, hora local de la operadora.</summary>
public sealed record ScheduleRequest(string StartTime, int Capacity, decimal Price, string CurrencyCode, ScheduleDays Days, string? PriceChangeReason = null);

public sealed record ScheduleDto(
    Guid TourScheduleId, Guid TourId, string StartTime, int Capacity, decimal Price, string CurrencyCode, string Status, ScheduleDays Days);

/// <summary>OffersPickup: el tour incluye PICKUP, así que al reservar se pide dónde recoger al cliente.</summary>
public sealed record TourDto(
    Guid TourId, Guid OperatorCompanyId, string OperatorName, string TimeZoneId, string Code, string Name, string? Description,
    int DurationMinutes, string? Restrictions, string? Recommendations, string Status, IReadOnlyList<ScheduleDto> Schedules,
    IReadOnlyList<TourFeatureDto> Features, bool OffersPickup, string? OperatorAddress);

public sealed record TourSummary(Guid TourId, Guid OperatorCompanyId, string OperatorName, string Code, string Name, int DurationMinutes, string Status);

public sealed record CalendarExceptionRequest(DateOnly Date, string Type, string? Reason);
public sealed record CalendarExceptionDto(Guid OperationCalendarExceptionId, DateOnly Date, string Type, string? Reason);

public sealed record PriceHistoryDto(decimal? PreviousPrice, decimal NewPrice, string CurrencyCode, DateTime EffectiveFrom, Guid ChangedBy, string? Reason);

/// <summary>Cupos de un horario en una fecha. Bookable dice si el usuario actual puede reservarlo; Reason explica por qué no.</summary>
public sealed record AvailabilityDto(
    Guid TourScheduleId, DateOnly Date, string StartTime, int Capacity, int Held, int Available,
    decimal Price, string CurrencyCode, bool Bookable, string? Reason);
