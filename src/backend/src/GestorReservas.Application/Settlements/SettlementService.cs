using GestorReservas.Application.Abstractions;
using GestorReservas.Application.Common;
using GestorReservas.Domain.Common;
using GestorReservas.Domain.Entities;
using GestorReservas.Domain.Rules;
using Microsoft.EntityFrameworkCore;
using static GestorReservas.Domain.Common.Codes.SettlementStatus;

namespace GestorReservas.Application.Settlements;

/// <summary>
/// Saldo de una alianza en una moneda, para las reservas terminadas con fecha de tour en el rango.
/// Net, PendingNet...: positivo = la reservante le debe a la operadora; negativo = la operadora le debe a la reservante.
/// </summary>
public sealed record BalanceRowDto(
    Guid AllianceId, Guid OperatorCompanyId, string OperatorName, Guid ReservantCompanyId, string ReservantName,
    string CurrencyCode, string SettlementPeriod, int ReservationCount,
    decimal TotalCharged, decimal TotalCommission, decimal CollectedByReservant, decimal CollectedByOperator,
    decimal OperatorOwes, decimal ReservantOwes, decimal Net,
    decimal PendingNet, decimal InProcessNet, decimal PaidNet,
    bool CreditEnabled, decimal? CreditLimit, decimal? CreditUsed);

/// <summary>
/// Una reserva en las cuentas entre aliados. Los montos van en CurrencyCode (la moneda de liquidación). OriginalTotal y OriginalCurrencyCode son los de la reserva;
/// ExchangeRate es el tipo de cambio copiado al reservar (1 si es la misma moneda).
/// </summary>
public sealed record LedgerLineDto(
    Guid ReservationId, DateOnly TourDate, string TourName, string BranchName, string Status, string PaymentMode,
    int Participants, decimal Total, decimal Charged, decimal Commission, decimal CollectedByReservant, decimal CollectedByOperator,
    decimal OperatorOwes, decimal ReservantOwes, decimal Net, string CurrencyCode,
    Guid? SettlementId, string? SettlementStatus, string? ChargeAdjustmentReason,
    decimal OriginalTotal, string OriginalCurrencyCode, decimal ExchangeRate);

public sealed record SettlementDto(
    Guid SettlementId, Guid AllianceId, Guid OperatorCompanyId, string OperatorName, Guid ReservantCompanyId, string ReservantName,
    string CurrencyCode, DateOnly PeriodFrom, DateOnly PeriodTo, string Status, int ReservationCount,
    decimal TotalCharged, decimal TotalCommission, decimal OperatorOwes, decimal ReservantOwes, decimal NetAmount,
    Guid ProposedByCompanyId, DateTime CreatedAt, DateTime? AcceptedAt, DateTime? PaidAt, string? PaymentReference,
    DateTime? RejectedAt, string? RejectionReason, string? Notes,
    bool CanAccept, bool CanReject, bool CanMarkPaid, IReadOnlyList<LedgerLineDto>? Lines);

public sealed record CreateSettlementRequest(Guid AllianceId, string CurrencyCode, DateOnly PeriodFrom, DateOnly PeriodTo, string? Notes);
public sealed record SettlementPaidRequest(string? PaymentReference);

/// <summary>
/// Cuentas entre aliados y liquidaciones (decisión 2026-12-10). Las dos empresas de la alianza ven los mismos números.
/// Una empresa propone una liquidación con las reservas terminadas y sin liquidar de un período; la otra la acepta
/// (queda conciliada) o la rechaza; quien recibe el dinero la marca como pagada.
/// </summary>
public sealed class SettlementService(IAppDbContext db, IUnitOfWork uow, ICurrentUser user, IClock clock)
{
    private sealed record Line(LedgerRow Row, string TourName, string BranchName, string? Adjustment);

    // ---------- Reportes ----------

    public async Task<IReadOnlyList<BalanceRowDto>> BalancesAsync(DateOnly? from, DateOnly? to, Guid? allianceId, CancellationToken ct)
    {
        var lines = await LinesAsync(from, to, allianceId, null, ct);
        var allianceIds = lines.Select(l => l.Row.AllianceId!.Value).Distinct().ToList();
        var alliances = await db.Alliances.AsNoTracking().Where(a => allianceIds.Contains(a.AllianceId))
            .Select(a => new
            {
                a.AllianceId, a.OperatorCompanyId, OperatorName = a.OperatorCompany!.CommercialName,
                a.ReservantCompanyId, ReservantName = a.ReservantCompany!.CommercialName,
                a.SettlementPeriod, a.CreditEnabled, a.CreditLimit, a.CurrencyCode,
            }).ToDictionaryAsync(a => a.AllianceId, ct);

        var result = new List<BalanceRowDto>();
        foreach (var g in lines.GroupBy(l => (AllianceId: l.Row.AllianceId!.Value, CurrencyCode: l.Row.Currency)))
        {
            var a = alliances[g.Key.AllianceId];
            var b = g.Select(l => (l.Row, Balance: l.Row.SettledBalance)).ToList();
            decimal NetWhere(Func<string?, bool> state) => b.Where(x => state(x.Row.SettlementStatus)).Sum(x => x.Balance.Net);
            decimal? creditUsed = a.CreditEnabled && g.Key.CurrencyCode == a.CurrencyCode
                ? await Ledger.CreditUsedAsync(db, a.AllianceId, a.CurrencyCode, null, ct) : null;
            result.Add(new BalanceRowDto(
                a.AllianceId, a.OperatorCompanyId, a.OperatorName, a.ReservantCompanyId, a.ReservantName,
                g.Key.CurrencyCode, a.SettlementPeriod, b.Count,
                b.Sum(x => x.Balance.Charged), b.Sum(x => x.Balance.Commission),
                b.Sum(x => x.Balance.CollectedByReservant), b.Sum(x => x.Balance.CollectedByOperator),
                b.Sum(x => x.Balance.OperatorOwes), b.Sum(x => x.Balance.ReservantOwes), b.Sum(x => x.Balance.Net),
                NetWhere(s => s is null), NetWhere(s => s is Proposed or Accepted), NetWhere(s => s is Paid),
                a.CreditEnabled, a.CreditLimit, creditUsed));
        }
        return result.OrderBy(r => r.OperatorName).ThenBy(r => r.ReservantName).ThenBy(r => r.CurrencyCode).ToList();
    }

    /// <summary>Detalle por reserva. state: pending (sin liquidar), in_process (propuesta o aceptada), paid, o vacío para todas.</summary>
    public async Task<IReadOnlyList<LedgerLineDto>> LedgerAsync(
        DateOnly? from, DateOnly? to, Guid? allianceId, string? currency, string? state, CancellationToken ct)
    {
        var lines = await LinesAsync(from, to, allianceId, currency, ct);
        var filtered = (state?.Trim().ToLowerInvariant()) switch
        {
            "pending" => lines.Where(l => l.Row.SettlementStatus is null),
            "in_process" => lines.Where(l => l.Row.SettlementStatus is Proposed or Accepted),
            "paid" => lines.Where(l => l.Row.SettlementStatus is Paid),
            _ => lines,
        };
        return filtered.Select(ToLine).ToList();
    }

    /// <summary>Reservas terminadas de una alianza que movieron dinero (las directas no se liquidan con nadie). Las liquidaciones rechazadas sueltan sus reservas, así que no aparecen aquí.</summary>
    private async Task<List<Line>> LinesAsync(DateOnly? from, DateOnly? to, Guid? allianceId, string? currency, CancellationToken ct)
    {
        var settleable = PaymentRules.Settleable.ToArray();
        var q = db.Reservations.AsNoTracking().Where(r => r.AllianceId != null && settleable.Contains(r.ReservationStatus!.Code));
        if (from is { } f) q = q.Where(r => r.TourDate >= f);
        if (to is { } t) q = q.Where(r => r.TourDate <= t);
        if (allianceId is { } a) q = q.Where(r => r.AllianceId == a);
        if (!string.IsNullOrWhiteSpace(currency)) q = q.Where(r => (r.SettlementCurrencyCode ?? r.CurrencyCode) == currency.ToUpper());
        return await LoadLinesAsync(q, ct);
    }

    private static async Task<List<Line>> LoadLinesAsync(IQueryable<Reservation> q, CancellationToken ct)
    {
        var rows = await q.OrderBy(r => r.TourDate).ThenBy(r => r.CreatedAt)
            .Select(r => new
            {
                Row = new LedgerRow(r.ReservationId, r.AllianceId, r.ReservationStatus!.Code, r.PaymentMode, r.TourDate,
                    r.PriceSnapshot, r.NumberOfParticipants, r.CurrencyCode, r.CommissionAmountSnapshot,
                    r.PenaltyPercent, r.ChargedAmount, r.SettlementId, r.Settlement != null ? r.Settlement.Status : null, r.CommissionOverride,
                    r.SettlementCurrencyCode, r.ExchangeRateSnapshot),
                TourName = r.TourSchedule!.Tour!.Name,
                BranchName = r.Branch!.Name,
                r.ChargeAdjustmentReason,
            }).ToListAsync(ct);
        return rows.Select(x => new Line(x.Row, x.TourName, x.BranchName, x.ChargeAdjustmentReason))
            .Where(l => l.Row.Charged > 0 || l.Row.SettlementId is not null)
            .ToList();
    }

    private static LedgerLineDto ToLine(Line l)
    {
        var row = l.Row;
        var b = row.SettledBalance;
        return new LedgerLineDto(row.ReservationId, row.TourDate, l.TourName, l.BranchName, row.Status, row.PaymentMode,
            row.Participants, Math.Round(row.Total * row.Rate, 2, MidpointRounding.AwayFromZero), b.Charged, b.Commission,
            b.CollectedByReservant, b.CollectedByOperator, b.OperatorOwes, b.ReservantOwes, b.Net, row.Currency,
            row.SettlementId, row.SettlementStatus, l.Adjustment, row.Total, row.CurrencyCode, row.Rate);
    }

    // ---------- Liquidaciones ----------

    public async Task<IReadOnlyList<SettlementDto>> ListAsync(Guid? allianceId, string? status, CancellationToken ct)
    {
        var q = db.Settlements.AsNoTracking().Include(s => s.Alliance!).ThenInclude(a => a.OperatorCompany)
            .Include(s => s.Alliance!).ThenInclude(a => a.ReservantCompany).AsQueryable();
        if (allianceId is { } a) q = q.Where(s => s.AllianceId == a);
        if (!string.IsNullOrWhiteSpace(status)) q = q.Where(s => s.Status == status.ToUpper());
        var items = await q.OrderByDescending(s => s.PeriodTo).ThenByDescending(s => s.CreatedAt).Take(500).ToListAsync(ct);
        return items.Select(s => ToDto(s, null)).ToList();
    }

    public async Task<SettlementDto> GetAsync(Guid id, CancellationToken ct)
    {
        var s = await LoadAsync(id, ct);
        var lines = await LoadLinesAsync(db.Reservations.AsNoTracking().Where(r => r.SettlementId == id), ct);
        return ToDto(s, lines.Select(ToLine).ToList());
    }

    /// <summary>Toma todas las reservas terminadas y sin liquidar de la alianza, en esa moneda y período (fecha del tour).</summary>
    public async Task<SettlementDto> CreateAsync(CreateSettlementRequest r, CancellationToken ct)
    {
        new Validator()
            .Currency(r.CurrencyCode, "currencyCode")
            .Check(r.PeriodFrom <= r.PeriodTo, "periodTo", "Must be on or after the start date.")
            .MaxLength(r.Notes, "notes", 1000)
            .ThrowIfInvalid();
        var alliance = await db.Alliances.FirstOrDefaultAsync(a => a.AllianceId == r.AllianceId, ct) ?? throw new NotFoundException("Alliance");
        var side = SideOf(alliance);
        var today = DateOnly.FromDateTime(clock.UtcNow);
        if (r.PeriodTo > today)
            throw new BusinessRuleException("period_not_closed", "A settlement can only include tours up to today.");

        var id = await uow.InTransactionAsync(async tct =>
        {
            await uow.LockAllianceAsync(alliance.AllianceId, tct);
            var settleable = PaymentRules.Settleable.ToArray();
            var reservations = await db.Reservations
                .Where(x => x.AllianceId == alliance.AllianceId && (x.SettlementCurrencyCode ?? x.CurrencyCode) == r.CurrencyCode && x.SettlementId == null
                    && x.TourDate >= r.PeriodFrom && x.TourDate <= r.PeriodTo && settleable.Contains(x.ReservationStatus!.Code))
                .Include(x => x.ReservationStatus)
                .ToListAsync(tct);
            var rows = reservations
                .Select(x => (Entity: x, Row: new LedgerRow(x.ReservationId, x.AllianceId, x.ReservationStatus!.Code, x.PaymentMode, x.TourDate,
                    x.PriceSnapshot, x.NumberOfParticipants, x.CurrencyCode, x.CommissionAmountSnapshot, x.PenaltyPercent, x.ChargedAmount, null, null, x.CommissionOverride,
                    x.SettlementCurrencyCode, x.ExchangeRateSnapshot)))
                .Where(x => x.Row.Charged > 0)
                .ToList();
            if (rows.Count == 0)
                throw new BusinessRuleException("nothing_to_settle", "There are no finished reservations pending settlement in that period.");

            var balances = rows.Select(x => x.Row.SettledBalance).ToList();
            var settlement = new Settlement
            {
                SettlementId = Guid.CreateVersion7(),
                AllianceId = alliance.AllianceId,
                CurrencyCode = r.CurrencyCode,
                PeriodFrom = r.PeriodFrom,
                PeriodTo = r.PeriodTo,
                Status = Proposed,
                ReservationCount = rows.Count,
                TotalCharged = balances.Sum(b => b.Charged),
                TotalCommission = balances.Sum(b => b.Commission),
                OperatorOwes = balances.Sum(b => b.OperatorOwes),
                ReservantOwes = balances.Sum(b => b.ReservantOwes),
                NetAmount = balances.Sum(b => b.Net),
                ProposedByCompanyId = side == Side.Reservant ? alliance.ReservantCompanyId : alliance.OperatorCompanyId,
                Notes = r.Notes?.Trim(),
            };
            // Primero se guarda la liquidación: las reservas la referencian con una llave foránea.
            db.Settlements.Add(settlement);
            await db.SaveChangesAsync(tct);
            foreach (var x in rows)
            {
                x.Entity.SettlementId = settlement.SettlementId;
                // Se guarda el cargo para que el número quede fijo aunque cambie la regla por defecto.
                x.Entity.ChargedAmount ??= x.Row.Charged;
            }
            await db.SaveChangesAsync(tct);
            return settlement.SettlementId;
        }, ct);
        return await GetAsync(id, ct);
    }

    /// <summary>La otra empresa revisa el detalle y la acepta: queda conciliada.</summary>
    public async Task<SettlementDto> AcceptAsync(Guid id, CancellationToken ct)
    {
        var s = await LoadAsync(id, ct);
        if (!CanAccept(s))
            throw s.Status != Proposed
                ? new BusinessRuleException("invalid_transition", $"A settlement in status {s.Status} can't be accepted.")
                : new ForbiddenException("The other company must accept this settlement.");
        s.Status = Accepted;
        s.AcceptedAt = clock.UtcNow;
        s.AcceptedBy = user.UserId;
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    /// <summary>Cualquiera de las dos la rechaza antes de pagarse. Sus reservas vuelven a quedar pendientes.</summary>
    public async Task<SettlementDto> RejectAsync(Guid id, string? reason, CancellationToken ct)
    {
        new Validator().Required(reason, "reason", 500).ThrowIfInvalid();
        var s = await LoadAsync(id, ct);
        SideOf(s.Alliance!);
        if (s.Status is not (Proposed or Accepted))
            throw new BusinessRuleException("invalid_transition", $"A settlement in status {s.Status} can't be rejected.");
        await uow.InTransactionAsync(async tct =>
        {
            var reservations = await db.Reservations.Where(r => r.SettlementId == id).ToListAsync(tct);
            foreach (var r in reservations) r.SettlementId = null;
            s.Status = Rejected;
            s.RejectedAt = clock.UtcNow;
            s.RejectedBy = user.UserId;
            s.RejectionReason = reason!.Trim();
            await db.SaveChangesAsync(tct);
            return true;
        }, ct);
        return await GetAsync(id, ct);
    }

    /// <summary>Quien recibe el dinero confirma que lo recibió. Si el neto es cero, cualquiera de las dos la cierra.</summary>
    public async Task<SettlementDto> MarkPaidAsync(Guid id, SettlementPaidRequest r, CancellationToken ct)
    {
        new Validator().MaxLength(r.PaymentReference, "paymentReference", 200).ThrowIfInvalid();
        var s = await LoadAsync(id, ct);
        if (!CanMarkPaid(s))
            throw s.Status != Accepted
                ? new BusinessRuleException("invalid_transition", "Only an accepted settlement can be marked as paid.")
                : new ForbiddenException("The company that receives the money marks the settlement as paid.");
        s.Status = Paid;
        s.PaidAt = clock.UtcNow;
        s.PaidBy = user.UserId;
        s.PaymentReference = r.PaymentReference?.Trim();
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    // ---------- Ayudantes ----------

    private enum Side { Operator, Reservant, SuperAdmin }

    private Side SideOf(Alliance a)
    {
        if (user.IsSuperAdmin) return Side.SuperAdmin;
        if (user.CompanyId == a.OperatorCompanyId) return Side.Operator;
        if (user.CompanyId == a.ReservantCompanyId) return Side.Reservant;
        throw new ForbiddenException("Only the two companies of the alliance can do this.");
    }

    private bool IsCompany(Guid companyId) => user.IsSuperAdmin || user.CompanyId == companyId;

    private bool CanAccept(Settlement s) => s.Status == Proposed
        && (user.IsSuperAdmin || (IsMember(s) && user.CompanyId != s.ProposedByCompanyId));

    private bool CanMarkPaid(Settlement s)
    {
        if (s.Status != Accepted) return false;
        var a = s.Alliance!;
        return s.NetAmount switch
        {
            > 0 => IsCompany(a.OperatorCompanyId),
            < 0 => IsCompany(a.ReservantCompanyId),
            _ => user.IsSuperAdmin || IsMember(s),
        };
    }

    private bool IsMember(Settlement s) => user.CompanyId == s.Alliance!.OperatorCompanyId || user.CompanyId == s.Alliance.ReservantCompanyId;

    private async Task<Settlement> LoadAsync(Guid id, CancellationToken ct) =>
        await db.Settlements.Include(s => s.Alliance!).ThenInclude(a => a.OperatorCompany)
            .Include(s => s.Alliance!).ThenInclude(a => a.ReservantCompany)
            .FirstOrDefaultAsync(s => s.SettlementId == id, ct) ?? throw new NotFoundException("Settlement");

    private SettlementDto ToDto(Settlement s, IReadOnlyList<LedgerLineDto>? lines)
    {
        var a = s.Alliance!;
        return new SettlementDto(s.SettlementId, s.AllianceId, a.OperatorCompanyId, a.OperatorCompany!.CommercialName,
            a.ReservantCompanyId, a.ReservantCompany!.CommercialName, s.CurrencyCode, s.PeriodFrom, s.PeriodTo, s.Status,
            s.ReservationCount, s.TotalCharged, s.TotalCommission, s.OperatorOwes, s.ReservantOwes, s.NetAmount,
            s.ProposedByCompanyId, s.CreatedAt, s.AcceptedAt, s.PaidAt, s.PaymentReference, s.RejectedAt, s.RejectionReason, s.Notes,
            CanAccept(s), s.Status is Proposed or Accepted && (user.IsSuperAdmin || IsMember(s)), CanMarkPaid(s), lines);
    }
}
