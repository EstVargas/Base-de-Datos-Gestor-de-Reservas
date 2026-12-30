using GestorReservas.Application.Abstractions;
using GestorReservas.Application.Common;
using GestorReservas.Domain.Common;
using GestorReservas.Domain.Rules;
using Microsoft.EntityFrameworkCore;

namespace GestorReservas.Application.Reports;

/// <summary>
/// Dinero de una o varias reservas, en la moneda del tour. Total = CommissionCollected + Balance + OnCredit + PaidOnline.
/// </summary>
/// <param name="Total">Precio del tour, o lo que se cobró al final si la reserva ya terminó.</param>
/// <param name="CommissionCollected">Comisión que la reservante ya se dejó de lo que cobró al cliente.</param>
/// <param name="Balance">Lo que el cliente le paga a la operadora el día del tour.</param>
/// <param name="OnCredit">Lo que la reservante le queda debiendo a la operadora.</param>
/// <param name="CommissionOwed">Comisión que la operadora le queda debiendo a la reservante.</param>
/// <param name="PaidOnline">Lo que el cliente ya le pagó a la operadora en su web.</param>
public sealed record OperationsMoney(
    decimal Total, decimal CommissionCollected, decimal Balance, decimal OnCredit, decimal CommissionOwed, decimal PaidOnline = 0)
{
    /// <summary>Lo que le queda a la operadora: lo que cobra (también en su web) más el crédito, menos las comisiones que debe.</summary>
    public decimal Net => Balance + PaidOnline + OnCredit - CommissionOwed;

    public static OperationsMoney From(ReservationBalance b, decimal? paidOnline)
    {
        var balance = PaymentRules.AfterPaidOnline(b.CollectedByOperator, paidOnline);
        return new(b.Charged, b.Charged - b.CollectedByOperator - b.ReservantOwes, balance, b.ReservantOwes, b.OperatorOwes, b.CollectedByOperator - balance);
    }

    public static OperationsMoney Sum(IEnumerable<OperationsMoney> items) => items.Aggregate(
        new OperationsMoney(0, 0, 0, 0, 0, 0),
        (a, b) => new(a.Total + b.Total, a.CommissionCollected + b.CommissionCollected, a.Balance + b.Balance,
            a.OnCredit + b.OnCredit, a.CommissionOwed + b.CommissionOwed, a.PaidOnline + b.PaidOnline));
}

/// <param name="ReservantName">Null si la reserva no viene de una empresa aliada.</param>
/// <param name="PaymentMode">El de la reserva, o PAID_ONLINE si el cliente ya pagó en la web de la operadora.</param>
public sealed record OperationsLine(
    Guid ReservationId, string Status, string StartTime, string TourName, string? ReservantName, string? BranchName,
    string? ContactName, string? ContactPhone, int People, string? PickupNotes, string PaymentMode, string CurrencyCode, OperationsMoney Money);

/// <summary>Reservas que se recogen a la misma hora en el mismo lugar.</summary>
/// <param name="PickupType">BRANCH o CUSTOM se juntan como PICKUP; OWN_WAY si llegan por su cuenta; null si la reserva no lo tiene.</param>
/// <param name="Time">Null si llegan por su cuenta o si falta poner la hora.</param>
public sealed record OperationsGroup(string? PickupType, string? Time, string? Place, int People, IReadOnlyList<OperationsLine> Lines);

public sealed record OperationsModeTotal(string PaymentMode, int Reservations, int People, OperationsMoney Money);

/// <summary>Totales de una moneda. Nunca se suman monedas distintas.</summary>
public sealed record OperationsCurrencyTotal(
    string CurrencyCode, int Reservations, int People, OperationsMoney Money, IReadOnlyList<OperationsModeTotal> ByMode);

/// <param name="Groups">Reservas confirmadas, completadas y no-show, por hora y lugar de pick up.</param>
/// <param name="CancelledWithCharge">Canceladas que igual cobran un cargo: suman dinero en los totales, pero no reservas ni personas.</param>
/// <param name="PendingReservations">Solicitadas sin confirmar. No están en los grupos ni en los totales.</param>
public sealed record DailyOperationsDto(
    DateOnly Date, Guid OperatorCompanyId, string OperatorName, int Reservations, int People,
    int PendingReservations, int PendingPeople,
    IReadOnlyList<OperationsGroup> Groups, IReadOnlyList<OperationsLine> CancelledWithCharge, IReadOnlyList<OperationsCurrencyTotal> Totals);

/// <summary>Reporte de operaciones de un día para la operadora: a quién recoger, cuándo, dónde y cuánto se cobra.</summary>
public sealed class DailyOperationsService(IAppDbContext db, ICurrentUser user)
{
    private const string PickupGroup = "PICKUP";
    private static readonly string[] Running = [Codes.Reservation.Confirmed, Codes.Reservation.Completed, Codes.Reservation.NoShow];
    private static readonly string[] Relevant = [.. Running, Codes.Reservation.Requested, Codes.Reservation.Cancelled];

    /// <param name="operatorCompanyId">Solo lo usa el Super Admin; una operadora siempre ve su propio reporte.</param>
    public async Task<DailyOperationsDto> GetAsync(DateOnly date, Guid? operatorCompanyId, CancellationToken ct)
    {
        var companyId = user.IsSuperAdmin ? operatorCompanyId : user.CompanyId;
        if (companyId is null)
            throw new ValidationException(new Dictionary<string, string[]> { ["operatorCompanyId"] = ["Required."] });
        var company = await db.Companies.AsNoTracking().Where(c => c.CompanyId == companyId)
            .Select(c => new { c.CommercialName, Type = c.CompanyType!.Code }).FirstOrDefaultAsync(ct) ?? throw new NotFoundException("Company");
        if (company.Type != Codes.CompanyType.Operator)
            throw new ForbiddenException("Only operators have a daily operations report.");

        // La operadora sale del tour y no de la alianza, para incluir cualquier reserva de sus tours.
        var rows = await db.Reservations.AsNoTracking()
            .Where(r => r.TourDate == date && r.TourSchedule!.Tour!.OperatorCompanyId == companyId && Relevant.Contains(r.ReservationStatus!.Code))
            .Select(r => new
            {
                r.ReservationId, Status = r.ReservationStatus!.Code, r.TourSchedule!.StartTime, TourName = r.TourSchedule.Tour!.Name,
                ReservantName = r.AllianceId == null ? null : r.Alliance!.ReservantCompany!.CommercialName, BranchName = r.Branch!.Name,
                r.NumberOfParticipants, r.PickupType, r.PickupAddress, r.PickupNotes, r.PickupTime,
                r.PaymentMode, r.PriceSnapshot, r.CurrencyCode, r.CommissionAmountSnapshot, r.PenaltyPercent, r.ChargedAmount, r.CommissionOverride,
                PaidOnline = r.WebsiteBooking != null ? r.WebsiteBooking.PaidAmount : null,
                // El primero que tenga teléfono; si nadie tiene, el primero.
                Contact = r.Participants.OrderBy(p => p.Phone == null || p.Phone == "" ? 1 : 0).ThenBy(p => p.LastName).ThenBy(p => p.FirstName)
                    .Select(p => new { p.FirstName, p.LastName, p.Phone }).FirstOrDefault(),
            }).ToListAsync(ct);

        var all = rows.Select(r =>
        {
            var total = r.PriceSnapshot * r.NumberOfParticipants;
            // Una reserva confirmada todavía no tiene cobro final: se espera el total.
            var charged = r.ChargedAmount ?? PaymentRules.DefaultCharge(r.Status, total, r.PenaltyPercent) ?? total;
            var money = OperationsMoney.From(PaymentRules.Balance(r.PaymentMode, total, r.CommissionAmountSnapshot, charged, r.CommissionOverride), r.PaidOnline);
            var line = new OperationsLine(r.ReservationId, r.Status, r.StartTime.ToString("HH:mm"), r.TourName, r.ReservantName, r.BranchName,
                r.Contact is null ? null : $"{r.Contact.FirstName} {r.Contact.LastName}".Trim(),
                string.IsNullOrWhiteSpace(r.Contact?.Phone) ? null : r.Contact.Phone,
                r.NumberOfParticipants, r.PickupNotes, r.PaidOnline > 0 ? Codes.WebsitePayment.PaidOnline : r.PaymentMode, r.CurrencyCode, money);
            var type = r.PickupType is null or Codes.Pickup.OwnWay ? r.PickupType : PickupGroup;
            return (Line: line, Type: type, Time: type == PickupGroup ? r.PickupTime : null,
                Place: type == PickupGroup ? CleanPlace(r.PickupAddress) : null);
        }).OrderBy(x => x.Line.StartTime).ThenBy(x => x.Line.TourName).ThenBy(x => x.Line.ContactName).ToList();

        var running = all.Where(x => Running.Contains(x.Line.Status)).ToList();
        // Primero los pick ups por hora, luego los que no tienen hora puesta y al final los que llegan por su cuenta.
        var groups = running
            .GroupBy(x => (x.Type, x.Time, Place: x.Place?.ToUpperInvariant()))
            .OrderBy(g => g.Key.Type == PickupGroup ? 0 : 1).ThenBy(g => g.Key.Time is null).ThenBy(g => g.Key.Time)
            .ThenBy(g => g.Key.Type is null).ThenBy(g => g.Key.Place)
            .Select(g => new OperationsGroup(g.Key.Type, g.Key.Time?.ToString("HH:mm"), g.First().Place,
                g.Sum(x => x.Line.People), g.Select(x => x.Line).ToList()))
            .ToList();

        var cancelled = all.Where(x => x.Line.Status == Codes.Reservation.Cancelled && x.Line.Money.Total > 0).Select(x => x.Line).ToList();
        var pending = all.Where(x => x.Line.Status == Codes.Reservation.Requested).ToList();
        var totals = running.Select(x => x.Line).Concat(cancelled).GroupBy(l => l.CurrencyCode).OrderBy(g => g.Key)
            .Select(g => new OperationsCurrencyTotal(g.Key, Count(g), People(g), OperationsMoney.Sum(g.Select(l => l.Money)),
                g.GroupBy(l => l.PaymentMode).OrderBy(m => Array.IndexOf(Codes.PaymentMode.All, m.Key))
                    .Select(m => new OperationsModeTotal(m.Key, Count(m), People(m), OperationsMoney.Sum(m.Select(l => l.Money)))).ToList()))
            .ToList();

        return new DailyOperationsDto(date, companyId.Value, company.CommercialName, running.Count, running.Sum(x => x.Line.People),
            pending.Count, pending.Sum(x => x.Line.People), groups, cancelled, totals);
    }

    private static int Count(IEnumerable<OperationsLine> lines) => lines.Count(l => l.Status != Codes.Reservation.Cancelled);
    private static int People(IEnumerable<OperationsLine> lines) => lines.Where(l => l.Status != Codes.Reservation.Cancelled).Sum(l => l.People);

    /// <summary>"Hotel  X " y "Hotel X" son el mismo lugar.</summary>
    private static string? CleanPlace(string? address) =>
        string.IsNullOrWhiteSpace(address) ? null : string.Join(' ', address.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
