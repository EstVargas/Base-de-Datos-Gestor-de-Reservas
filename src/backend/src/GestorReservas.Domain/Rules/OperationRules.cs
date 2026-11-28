using GestorReservas.Domain.Entities;

namespace GestorReservas.Domain.Rules;

/// <summary>Reglas de calendario, ventana de modificación y comisiones.</summary>
public static class OperationRules
{
    /// <summary>Spec 2.8: una reserva solo se modifica si faltan más de 48 horas para el inicio.</summary>
    public static readonly TimeSpan ModificationWindow = TimeSpan.FromHours(48);

    /// <summary>¿El horario opera ese día de la semana y la fecha no es una excepción? (spec 2.5).</summary>
    public static bool IsOperatingOn(OperationCalendar? calendar, IEnumerable<DateOnly> exceptionDates, DateOnly date)
    {
        if (calendar is null)
            return false;
        var runsThatDay = date.DayOfWeek switch
        {
            DayOfWeek.Monday => calendar.Monday,
            DayOfWeek.Tuesday => calendar.Tuesday,
            DayOfWeek.Wednesday => calendar.Wednesday,
            DayOfWeek.Thursday => calendar.Thursday,
            DayOfWeek.Friday => calendar.Friday,
            DayOfWeek.Saturday => calendar.Saturday,
            _ => calendar.Sunday,
        };
        return runsThatDay && !exceptionDates.Contains(date);
    }

    /// <summary>Hora de inicio del tour en UTC, usando la zona horaria de la reserva o de la operadora.</summary>
    public static DateTime StartUtc(DateOnly date, TimeOnly startTime, string timeZoneId)
    {
        var local = date.ToDateTime(startTime, DateTimeKind.Unspecified);
        return TimeZoneInfo.ConvertTimeToUtc(local, TimeZoneInfo.FindSystemTimeZoneById(timeZoneId));
    }

    public static bool CanModify(DateTime tourStartUtc, DateTime nowUtc) => tourStartUtc - nowUtc > ModificationWindow;

    public static bool IsValidTimeZone(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return false;
        return TimeZoneInfo.TryFindSystemTimeZoneById(id, out _);
    }

    /// <summary>
    /// Comisión de una reserva (spec 2.10).
    /// PERCENTAGE: porcentaje del total (precio por persona × participantes).
    /// FIXED: monto fijo por participante.
    /// </summary>
    public static decimal Commission(string type, decimal value, decimal unitPrice, int participants) => type switch
    {
        "PERCENTAGE" => Math.Round(unitPrice * participants * value / 100m, 2, MidpointRounding.AwayFromZero),
        "FIXED" => Math.Round(value * participants, 2, MidpointRounding.AwayFromZero),
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Commission type must be PERCENTAGE or FIXED."),
    };
}
