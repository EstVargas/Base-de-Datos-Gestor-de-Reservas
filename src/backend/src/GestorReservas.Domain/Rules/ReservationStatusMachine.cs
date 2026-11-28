using static GestorReservas.Domain.Common.Codes.Reservation;

namespace GestorReservas.Domain.Rules;

/// <summary>Matriz de transición de estados de la reserva (spec 6.1).</summary>
public static class ReservationStatusMachine
{
    private static readonly Dictionary<string, string[]> Allowed = new()
    {
        [Requested] = [Confirmed, Rejected, Cancelled],
        [Confirmed] = [Cancelled, Completed, NoShow],
        [Rejected] = [],
        [Cancelled] = [],
        [Completed] = [],
        [NoShow] = [],
    };

    /// <summary>Estados que ocupan cupo (spec 2.5). Cancelada y Rechazada lo liberan.</summary>
    public static readonly IReadOnlyCollection<string> HoldingSeats = [Requested, Confirmed, Completed, NoShow];

    /// <summary>Estados en los que la reserva todavía se puede modificar.</summary>
    public static readonly IReadOnlyCollection<string> Editable = [Requested, Confirmed];

    public static bool CanTransition(string from, string to) =>
        Allowed.TryGetValue(from, out var targets) && targets.Contains(to);

    public static bool IsFinal(string status) => Allowed.TryGetValue(status, out var t) && t.Length == 0;
}
