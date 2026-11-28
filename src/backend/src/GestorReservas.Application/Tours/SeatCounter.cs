using GestorReservas.Application.Abstractions;
using GestorReservas.Domain.Entities;
using GestorReservas.Domain.Rules;
using Microsoft.EntityFrameworkCore;

namespace GestorReservas.Application.Tours;

/// <summary>
/// Cupos ocupados por horario y fecha (spec 2.5): reservas Solicitada, Confirmada, Completada y No Show.
/// Cuenta las reservas de todas las empresas: ignora el filtro de empresa a propósito, porque el cupo es compartido.
/// </summary>
public static class SeatCounter
{
    public static async Task<Dictionary<(Guid ScheduleId, DateOnly Date), int>> HeldAsync(
        IAppDbContext db, IReadOnlyCollection<Guid> scheduleIds, DateOnly from, DateOnly to, Guid? excludeReservationId, CancellationToken ct)
    {
        var rows = await db.Reservations.IgnoreQueryFilters([QueryFilters.Tenant])
            .Where(r => scheduleIds.Contains(r.TourScheduleId) && r.TourDate >= from && r.TourDate <= to
                && r.ReservationId != excludeReservationId
                && ReservationStatusMachine.HoldingSeats.Contains(r.ReservationStatus!.Code))
            .GroupBy(r => new { r.TourScheduleId, r.TourDate })
            .Select(g => new { g.Key.TourScheduleId, g.Key.TourDate, Seats = g.Sum(r => r.NumberOfParticipants) })
            .ToListAsync(ct);
        return rows.ToDictionary(r => (r.TourScheduleId, r.TourDate), r => r.Seats);
    }

    public static async Task<int> HeldAsync(IAppDbContext db, Guid scheduleId, DateOnly date, Guid? excludeReservationId, CancellationToken ct)
    {
        var held = await HeldAsync(db, [scheduleId], date, date, excludeReservationId, ct);
        return held.GetValueOrDefault((scheduleId, date));
    }
}
