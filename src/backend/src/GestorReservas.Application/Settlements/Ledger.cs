using GestorReservas.Application.Abstractions;
using GestorReservas.Domain.Common;
using GestorReservas.Domain.Rules;
using Microsoft.EntityFrameworkCore;

namespace GestorReservas.Application.Settlements;

/// <summary>Datos de una reserva que hacen falta para calcular cuánto se deben las dos empresas.</summary>
public sealed record LedgerRow(
    Guid ReservationId, Guid AllianceId, string Status, string PaymentMode, DateOnly TourDate,
    decimal UnitPrice, int Participants, string CurrencyCode, decimal CommissionAmount,
    decimal? PenaltyPercent, decimal? ChargedAmount, Guid? SettlementId, string? SettlementStatus, decimal? CommissionOverride)
{
    public decimal Total => UnitPrice * Participants;

    /// <summary>Lo que paga el cliente. Las reservas anteriores al bloque 8 no lo tienen guardado y se deduce del estado.</summary>
    public decimal Charged => ChargedAmount ?? PaymentRules.DefaultCharge(Status, Total, PenaltyPercent) ?? 0m;

    public ReservationBalance Balance => PaymentRules.Balance(PaymentMode, Total, CommissionAmount, Charged, CommissionOverride);
}

/// <summary>Consultas compartidas por reservas y liquidaciones.</summary>
public static class Ledger
{
    public static IQueryable<LedgerRow> Rows(IQueryable<Domain.Entities.Reservation> q) => q.Select(r => new LedgerRow(
        r.ReservationId, r.AllianceId, r.ReservationStatus!.Code, r.PaymentMode, r.TourDate,
        r.PriceSnapshot, r.NumberOfParticipants, r.CurrencyCode, r.CommissionAmountSnapshot,
        r.PenaltyPercent, r.ChargedAmount, r.SettlementId, r.Settlement != null ? r.Settlement.Status : null, r.CommissionOverride));

    /// <summary>
    /// Crédito usado de una alianza, en su moneda: reservas a crédito abiertas (total menos comisión) más las terminadas
    /// que todavía no se pagaron en una liquidación.
    /// </summary>
    public static async Task<decimal> CreditUsedAsync(IAppDbContext db, Guid allianceId, string currency, Guid? excludeReservationId, CancellationToken ct)
    {
        string[] open = [Codes.Reservation.Requested, Codes.Reservation.Confirmed];
        var rows = await Rows(db.Reservations.IgnoreQueryFilters([QueryFilters.Tenant])
                .Where(r => r.AllianceId == allianceId && r.PaymentMode == Codes.PaymentMode.Credit
                    && r.CurrencyCode == currency && r.ReservationId != excludeReservationId))
            .ToListAsync(ct);
        return rows.Sum(r =>
            open.Contains(r.Status) ? PaymentRules.CreditExposure(r.Total, r.CommissionAmount)
            : PaymentRules.Settleable.Contains(r.Status) && r.SettlementStatus != Codes.SettlementStatus.Paid ? r.Balance.ReservantOwes
            : 0m);
    }
}
