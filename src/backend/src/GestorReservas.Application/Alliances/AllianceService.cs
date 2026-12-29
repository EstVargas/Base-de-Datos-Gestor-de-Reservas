using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GestorReservas.Application.Abstractions;
using GestorReservas.Application.Common;
using GestorReservas.Domain.Common;
using GestorReservas.Domain.Entities;
using GestorReservas.Domain.Rules;
using Microsoft.EntityFrameworkCore;

namespace GestorReservas.Application.Alliances;

/// <param name="CreditEnabled">La reservante puede vender a crédito (el cliente le paga a ella y ella liquida después).</param>
/// <param name="CreditLimit">Máximo pendiente a crédito, en la moneda de la alianza. Null = sin límite.</param>
/// <param name="SettlementPeriod">WEEKLY, BIWEEKLY o MONTHLY. Null = MONTHLY.</param>
/// <param name="CurrencyMode">FIXED (todo en CurrencyCode, por defecto) o EXCHANGE_RATE (mezcla con SecondaryCurrencyCode).</param>
/// <param name="ExchangeRate">Unidades de CurrencyCode por 1 unidad de SecondaryCurrencyCode.</param>
public sealed record AllianceRequest(
    Guid? OperatorCompanyId, Guid ReservantCompanyId, string CommissionType, decimal CommissionValue,
    string CurrencyCode, DateOnly StartDate, DateOnly EndDate, string? Notes,
    bool CreditEnabled = false, decimal? CreditLimit = null, string? SettlementPeriod = null,
    string? CurrencyMode = null, string? SecondaryCurrencyCode = null, decimal? ExchangeRate = null);

/// <summary>Comisión de un tour dentro de la alianza; reemplaza la comisión general para ese tour.</summary>
public sealed record TourCommissionDto(Guid TourId, string? TourName, string CommissionType, decimal CommissionValue);

public sealed record AllianceDto(
    Guid AllianceId, Guid OperatorCompanyId, string OperatorName, Guid ReservantCompanyId, string ReservantName,
    string Status, string CommissionType, decimal CommissionValue, string CurrencyCode,
    DateOnly StartDate, DateOnly EndDate, string? Notes,
    bool CreditEnabled, decimal? CreditLimit, string SettlementPeriod, IReadOnlyList<TourCommissionDto> TourCommissions,
    string CurrencyMode, string? SecondaryCurrencyCode, decimal? ExchangeRate)
{
    /// <summary>
    /// Huella de las condiciones. La reservante la devuelve al aceptar: si la operadora las cambió mientras tanto, no coincide
    /// y tiene que revisarlas otra vez.
    /// </summary>
    public string TermsToken
    {
        get
        {
            static string N(decimal? d) => d?.ToString("0.######", CultureInfo.InvariantCulture) ?? "";
            var terms = string.Join('|', CommissionType, N(CommissionValue), CurrencyCode, StartDate.ToString("O"), EndDate.ToString("O"),
                CreditEnabled, N(CreditLimit), SettlementPeriod, CurrencyMode, SecondaryCurrencyCode, N(ExchangeRate),
                string.Join(';', TourCommissions.OrderBy(c => c.TourId).Select(c => $"{c.TourId}:{c.CommissionType}:{N(c.CommissionValue)}")), Notes);
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(terms)))[..16];
        }
    }
}

/// <param name="TermsToken">El <see cref="AllianceDto.TermsToken"/> de las condiciones que la reservante revisó.</param>
public sealed record AcceptAllianceRequest(string? TermsToken);

/// <summary>Un cambio en las condiciones de una alianza ya aceptada. TourName solo viene si es la comisión de un tour.</summary>
public sealed record AllianceChangeDto(
    Guid AllianceId, string OperatorName, Guid ReservantCompanyId, DateTime OccurredAt,
    string Field, string? TourName, string? Previous, string? Current);

/// <summary>
/// Alianzas comerciales (spec 2.13, 4.5). Las propone la operadora (o el Super Admin) y quedan PENDING
/// hasta que el administrador de la reservante las acepte.
/// Cambiar la comisión no afecta reservas existentes: cada reserva guarda su propia copia.
/// </summary>
public sealed class AllianceService(IAppDbContext db, ICurrentUser user, Catalogs catalogs, IClock clock)
{
    private static readonly string[] Statuses = [Codes.Status.Active, Codes.Status.Suspended, Codes.Status.Finished];
    private static readonly string[] ActiveOnly = [Codes.Status.Active];
    /// <summary>Una propuesta sin contestar también ocupa el periodo, para no mandar varias a la vez.</summary>
    private static readonly string[] OpenStatuses = [Codes.Status.Active, Codes.Alliance.Pending];
    private static readonly string[] CommissionTypes = ["PERCENTAGE", "FIXED"];

    private static IQueryable<AllianceDto> Project(IQueryable<Alliance> q) => q.Select(a => new AllianceDto(
        a.AllianceId, a.OperatorCompanyId, a.OperatorCompany!.CommercialName, a.ReservantCompanyId, a.ReservantCompany!.CommercialName,
        a.AllianceStatus!.Code, a.CommissionType, a.CommissionValue, a.CurrencyCode, a.StartDate, a.EndDate, a.Notes,
        a.CreditEnabled, a.CreditLimit, a.SettlementPeriod,
        a.TourCommissions.OrderBy(c => c.Tour!.Name)
            .Select(c => new TourCommissionDto(c.TourId, c.Tour!.Name, c.CommissionType, c.CommissionValue)).ToList(),
        a.CurrencyMode, a.SecondaryCurrencyCode, a.ExchangeRate));

    /// <summary>
    /// Alianzas de la empresa del usuario. Se quita el filtro de empresa para poder mostrar el nombre de la otra empresa en una
    /// alianza pendiente, así que aquí se repite la regla: solo las dos empresas de la alianza la ven.
    /// </summary>
    private IQueryable<Alliance> Visible() => db.Alliances.IgnoreQueryFilters([QueryFilters.Tenant])
        .Where(a => user.IsSuperAdmin || a.OperatorCompanyId == user.CompanyId || a.ReservantCompanyId == user.CompanyId);

    public async Task<IReadOnlyList<AllianceDto>> ListAsync(string? status, CancellationToken ct)
    {
        var q = Visible();
        if (!string.IsNullOrWhiteSpace(status)) q = q.Where(a => a.AllianceStatus!.Code == status.ToUpper());
        return await Project(q.OrderByDescending(a => a.StartDate)).ToListAsync(ct);
    }

    public async Task<AllianceDto> GetAsync(Guid id, CancellationToken ct) =>
        await Project(Visible().Where(a => a.AllianceId == id)).FirstOrDefaultAsync(ct) ?? throw new NotFoundException("Alliance");

    public async Task<AllianceDto> CreateAsync(AllianceRequest r, CancellationToken ct)
    {
        Validate(r);
        var operatorId = user.ActingCompany(r.OperatorCompanyId, "operatorCompanyId");
        await EnsureTypeAsync(operatorId, Codes.CompanyType.Operator, "operatorCompanyId", ct);
        await EnsureTypeAsync(r.ReservantCompanyId, Codes.CompanyType.Reservant, "reservantCompanyId", ct);
        if (operatorId == r.ReservantCompanyId)
            throw new BusinessRuleException("self_alliance", "A company can't create an alliance with itself.");

        await EnsureNoOverlapAsync(operatorId, r.ReservantCompanyId, r.StartDate, r.EndDate, null, OpenStatuses, ct);

        var alliance = new Alliance
        {
            AllianceId = Guid.CreateVersion7(),
            OperatorCompanyId = operatorId,
            ReservantCompanyId = r.ReservantCompanyId,
            AllianceStatusId = await catalogs.IdAsync<AllianceStatus>(Codes.Alliance.Pending, ct),
        };
        Apply(alliance, r);
        db.Alliances.Add(alliance);
        await db.SaveChangesAsync(ct);
        return await GetAsync(alliance.AllianceId, ct);
    }

    public async Task<AllianceDto> UpdateAsync(Guid id, AllianceRequest r, CancellationToken ct)
    {
        Validate(r);
        var alliance = await LoadForOperatorAsync(id, ct);
        // Decisión 2026-12-10: la moneda se elige al crear la alianza; después solo el Super Admin la cambia.
        if (!user.IsSuperAdmin && CurrencyChanged(alliance, r))
            throw new ForbiddenException("Only the Super Admin can change the alliance currency or exchange rate.");
        var status = await StatusOfAsync(alliance, ct);
        if (status == Codes.Alliance.Rejected)
            throw Closed();
        if (OpenStatuses.Contains(status))
            await EnsureNoOverlapAsync(alliance.OperatorCompanyId, alliance.ReservantCompanyId, r.StartDate, r.EndDate, id,
                status == Codes.Status.Active ? ActiveOnly : OpenStatuses, ct);
        Apply(alliance, r);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    /// <summary>
    /// Solo las alianzas activas permiten reservas nuevas. Las reservas ya hechas siguen igual. No sirve para saltarse la
    /// aceptación: una alianza pendiente solo la activa la reservante, y una finalizada no se reabre (se propone otra).
    /// </summary>
    public async Task<AllianceDto> SetStatusAsync(Guid id, StatusRequest r, CancellationToken ct)
    {
        var alliance = await LoadForOperatorAsync(id, ct);
        var statusId = await catalogs.RequireCodeAsync<AllianceStatus>(r.Status, "status", Statuses, ct);
        var current = await StatusOfAsync(alliance, ct);
        if (current == Codes.Alliance.Pending)
            throw new BusinessRuleException("alliance_not_accepted", "The reservant company has to accept this alliance first.");
        if (statusId != alliance.AllianceStatusId && current is Codes.Alliance.Rejected or Codes.Status.Finished)
            throw Closed();
        if (statusId == await catalogs.IdAsync<AllianceStatus>(Codes.Status.Active, ct))
            await EnsureNoOverlapAsync(alliance.OperatorCompanyId, alliance.ReservantCompanyId, alliance.StartDate, alliance.EndDate, id, ActiveOnly, ct);
        alliance.AllianceStatusId = statusId;
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    /// <summary>La reservante acepta las condiciones que revisó y la alianza queda activa. Ni el Super Admin puede aceptar por ella.</summary>
    public async Task<AllianceDto> AcceptAsync(Guid id, AcceptAllianceRequest r, CancellationToken ct)
    {
        var alliance = await LoadPendingForReservantAsync(id, ct);
        if ((await GetAsync(id, ct)).TermsToken != r.TermsToken)
            throw new ConflictException("alliance_terms_changed", "The terms changed since you opened them. Review them again.");
        await EnsureNoOverlapAsync(alliance.OperatorCompanyId, alliance.ReservantCompanyId, alliance.StartDate, alliance.EndDate, id, ActiveOnly, ct);
        alliance.AllianceStatusId = await catalogs.IdAsync<AllianceStatus>(Codes.Status.Active, ct);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<AllianceDto> RejectAsync(Guid id, CancellationToken ct)
    {
        var alliance = await LoadPendingForReservantAsync(id, ct);
        alliance.AllianceStatusId = await catalogs.IdAsync<AllianceStatus>(Codes.Alliance.Rejected, ct);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    /// <summary>La operadora retira una propuesta que la reservante todavía no contestó.</summary>
    public async Task WithdrawAsync(Guid id, CancellationToken ct)
    {
        var alliance = await LoadForOperatorAsync(id, ct);
        if (await StatusOfAsync(alliance, ct) != Codes.Alliance.Pending)
            throw new BusinessRuleException("alliance_not_pending", "This alliance is not waiting for an answer.");
        db.Alliances.Remove(alliance);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Condiciones que se avisan a la reservante cuando cambian.</summary>
    private static readonly string[] NoticeFields =
    [
        nameof(Alliance.CommissionType), nameof(Alliance.CommissionValue), nameof(Alliance.CreditEnabled), nameof(Alliance.CreditLimit),
        nameof(Alliance.StartDate), nameof(Alliance.EndDate), nameof(Alliance.SettlementPeriod), nameof(Alliance.CurrencyCode),
        nameof(Alliance.CurrencyMode), nameof(Alliance.SecondaryCurrencyCode), nameof(Alliance.ExchangeRate),
    ];

    /// <summary>
    /// Cambios de condiciones de los últimos días, del más nuevo al más viejo, para avisar a la reservante. Salen de AuditLog,
    /// que ya guarda cada cambio con su valor anterior. Lo que se editó antes de aceptar no cuenta: la reservante ya lo revisó.
    /// </summary>
    public async Task<IReadOnlyList<AllianceChangeDto>> ChangesAsync(int days, CancellationToken ct)
    {
        var since = clock.UtcNow.AddDays(-Math.Clamp(days, 1, 365));
        var alliances = await Visible().Where(a => Codes.Alliance.Accepted.Contains(a.AllianceStatus!.Code))
            .Select(a => new { a.AllianceId, OperatorName = a.OperatorCompany!.CommercialName, a.ReservantCompanyId })
            .ToDictionaryAsync(a => a.AllianceId, ct);
        if (alliances.Count == 0) return [];

        var ids = alliances.Keys.ToList();
        // Incluye las comisiones por tour ya quitadas: quitarla también es un cambio.
        var tours = await db.AllianceTourCommissions.IgnoreQueryFilters().Where(c => ids.Contains(c.AllianceId))
            .Select(c => new { c.AllianceTourCommissionId, c.AllianceId, TourName = c.Tour!.Name, c.CommissionType, c.CommissionValue })
            .ToDictionaryAsync(c => c.AllianceTourCommissionId, ct);
        var recordIds = ids.Concat(tours.Keys).Select(x => x.ToString()).ToList();
        var logs = await db.AuditLogs.IgnoreQueryFilters()
            .Where(l => l.OccurredAt >= since && recordIds.Contains(l.RecordId)
                && (l.EntityName == nameof(Alliance) || l.EntityName == nameof(AllianceTourCommission)))
            .OrderBy(l => l.OccurredAt).ThenBy(l => l.AuditLogId)
            .Select(l => new { l.EntityName, l.RecordId, l.Action, l.OccurredAt, l.PreviousValues, l.NewValues })
            .ToListAsync(ct);

        var pending = (await catalogs.IdAsync<AllianceStatus>(Codes.Alliance.Pending, ct)).ToString();
        var changes = new List<AllianceChangeDto>();
        foreach (var log in logs)
        {
            var recordId = Guid.Parse(log.RecordId);
            var tour = log.EntityName == nameof(AllianceTourCommission) ? tours[recordId] : null;
            var alliance = alliances[tour?.AllianceId ?? recordId];
            var before = Parse(log.PreviousValues);
            var after = Parse(log.NewValues);

            if (tour is null && before.GetValueOrDefault(nameof(Alliance.AllianceStatusId)) == pending)
            {
                changes.RemoveAll(c => c.AllianceId == recordId); // recién aceptada: todo lo anterior ya se revisó
                continue;
            }
            if (tour is null && log.Action != "UPDATE") continue;
            if (tour is not null && log.Action == "DELETE")
                before = new() { [nameof(Alliance.CommissionType)] = tour.CommissionType, [nameof(Alliance.CommissionValue)] = tour.CommissionValue.ToString(CultureInfo.InvariantCulture) };

            changes.AddRange(NoticeFields.Where(f => before.ContainsKey(f) || after.ContainsKey(f))
                .Select(f => new AllianceChangeDto(alliance.AllianceId, alliance.OperatorName, alliance.ReservantCompanyId, log.OccurredAt,
                    f, tour?.TourName, before.GetValueOrDefault(f), after.GetValueOrDefault(f))));
        }
        changes.Reverse();
        return changes;
    }

    private static Dictionary<string, string?> Parse(string? json) => json is null ? []
        : JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json)!
            .ToDictionary(p => p.Key, p => p.Value.ValueKind == JsonValueKind.Null ? null : p.Value.ToString());

    /// <summary>
    /// Reemplaza las comisiones por tour de la alianza. Solo afecta reservas nuevas: cada reserva guarda su copia.
    /// Un monto FIXED está en la moneda de la alianza, igual que la comisión general.
    /// </summary>
    public async Task<AllianceDto> SetTourCommissionsAsync(Guid id, IReadOnlyList<TourCommissionDto> items, CancellationToken ct)
    {
        items ??= [];
        var v = new Validator()
            .Check(items.Select(i => i.TourId).Distinct().Count() == items.Count, "items", "Each tour can only appear once.");
        for (var i = 0; i < items.Count; i++)
        {
            var type = items[i].CommissionType?.Trim().ToUpperInvariant();
            v.Check(CommissionTypes.Contains(type), $"items[{i}].commissionType", "Use PERCENTAGE or FIXED.")
             .Check(items[i].CommissionValue >= 0, $"items[{i}].commissionValue", "Can't be negative.")
             .Check(type != "PERCENTAGE" || items[i].CommissionValue <= 100, $"items[{i}].commissionValue", "A percentage can't be over 100.");
        }
        v.ThrowIfInvalid();

        var alliance = await LoadForOperatorAsync(id, ct);
        if (await StatusOfAsync(alliance, ct) == Codes.Alliance.Rejected)
            throw Closed();
        var tourIds = items.Select(i => i.TourId).ToList();
        var ownTours = await db.Tours.IgnoreQueryFilters([QueryFilters.Tenant])
            .CountAsync(t => tourIds.Contains(t.TourId) && t.OperatorCompanyId == alliance.OperatorCompanyId, ct);
        if (ownTours != tourIds.Count)
            throw new ValidationException(new Dictionary<string, string[]> { ["items"] = ["Every tour must belong to the operator of this alliance."] });

        // Las del mismo tour se actualizan en su lugar, así no choca el índice único (AllianceId, TourId).
        var existing = await db.AllianceTourCommissions.Where(c => c.AllianceId == id).ToListAsync(ct);
        foreach (var old in existing.Where(o => !tourIds.Contains(o.TourId)))
            db.AllianceTourCommissions.Remove(old);
        foreach (var item in items)
        {
            var row = existing.FirstOrDefault(o => o.TourId == item.TourId);
            if (row is null)
            {
                row = new AllianceTourCommission { AllianceTourCommissionId = Guid.CreateVersion7(), AllianceId = id, TourId = item.TourId };
                db.AllianceTourCommissions.Add(row);
            }
            row.CommissionType = item.CommissionType.Trim().ToUpperInvariant();
            row.CommissionValue = item.CommissionValue;
        }
        await db.SaveChangesAsync(ct);
        return await GetAsync(alliance.AllianceId, ct);
    }

    private async Task<Alliance> LoadForOperatorAsync(Guid id, CancellationToken ct)
    {
        var alliance = await db.Alliances.FirstOrDefaultAsync(a => a.AllianceId == id, ct) ?? throw new NotFoundException("Alliance");
        if (!user.IsSuperAdmin && user.CompanyId != alliance.OperatorCompanyId)
            throw new ForbiddenException("Only the operator company manages this alliance.");
        return alliance;
    }

    private async Task<Alliance> LoadPendingForReservantAsync(Guid id, CancellationToken ct)
    {
        var alliance = await db.Alliances.FirstOrDefaultAsync(a => a.AllianceId == id, ct) ?? throw new NotFoundException("Alliance");
        if (user.CompanyId != alliance.ReservantCompanyId)
            throw new ForbiddenException("Only the reservant company can answer this alliance.");
        if (await StatusOfAsync(alliance, ct) != Codes.Alliance.Pending)
            throw new BusinessRuleException("alliance_not_pending", "This alliance is not waiting for an answer.");
        return alliance;
    }

    private Task<string> StatusOfAsync(Alliance a, CancellationToken ct) =>
        db.AllianceStatuses.Where(s => s.Id == a.AllianceStatusId).Select(s => s.Code).FirstAsync(ct);

    private static BusinessRuleException Closed() =>
        new("alliance_closed", "This alliance is closed. Create a new one for the reservant company to accept.");

    private static void Validate(AllianceRequest r)
    {
        var type = r.CommissionType?.Trim().ToUpperInvariant();
        new Validator()
            .Check(CommissionTypes.Contains(type), "commissionType", "Use PERCENTAGE or FIXED.")
            .Check(r.CommissionValue >= 0, "commissionValue", "Can't be negative.")
            .Check(type != "PERCENTAGE" || r.CommissionValue <= 100, "commissionValue", "A percentage can't be over 100.")
            .Currency(r.CurrencyCode, "currencyCode")
            .Check(r.StartDate <= r.EndDate, "endDate", "Must be on or after the start date.")
            .MaxLength(r.Notes, "notes", 1000)
            .Check(r.CreditLimit is null or >= 0, "creditLimit", "Can't be negative.")
            .Check(r.CurrencyMode is null || Codes.CurrencyMode.All.Contains(r.CurrencyMode.Trim().ToUpperInvariant()),
                "currencyMode", "Use FIXED or EXCHANGE_RATE.")
            .Check(!IsExchange(r) || (r.SecondaryCurrencyCode is { Length: 3 } sc && sc.All(char.IsAsciiLetterUpper) && sc != r.CurrencyCode),
                "secondaryCurrencyCode", "Pick a second currency, different from the alliance currency.")
            .Check(!IsExchange(r) || r.ExchangeRate > 0, "exchangeRate", "Must be more than 0.")
            .Check(!IsExchange(r) || r.ExchangeRate is not { } rate || rate == Math.Round(rate, PaymentRules.ExchangeRateDecimals),
                "exchangeRate", "Use up to 6 decimals.")
            .Check(r.SettlementPeriod is null || Codes.SettlementPeriod.All.Contains(r.SettlementPeriod.Trim().ToUpperInvariant()),
                "settlementPeriod", "Use WEEKLY, BIWEEKLY or MONTHLY.")
            .ThrowIfInvalid();
    }

    private static void Apply(Alliance a, AllianceRequest r)
    {
        a.CommissionType = r.CommissionType.Trim().ToUpperInvariant();
        a.CommissionValue = r.CommissionValue;
        a.CurrencyCode = r.CurrencyCode;
        a.StartDate = r.StartDate;
        a.EndDate = r.EndDate;
        a.Notes = r.Notes?.Trim();
        a.CreditEnabled = r.CreditEnabled;
        a.CreditLimit = r.CreditEnabled ? r.CreditLimit : null;
        a.SettlementPeriod = r.SettlementPeriod?.Trim().ToUpperInvariant() ?? Codes.SettlementPeriod.Monthly;
        a.CurrencyMode = IsExchange(r) ? Codes.CurrencyMode.ExchangeRate : Codes.CurrencyMode.Fixed;
        a.SecondaryCurrencyCode = IsExchange(r) ? r.SecondaryCurrencyCode : null;
        a.ExchangeRate = IsExchange(r) ? r.ExchangeRate : null;
    }

    private static bool IsExchange(AllianceRequest r) => r.CurrencyMode?.Trim().ToUpperInvariant() == Codes.CurrencyMode.ExchangeRate;

    private static bool CurrencyChanged(Alliance a, AllianceRequest r) =>
        a.CurrencyCode != r.CurrencyCode
        || a.CurrencyMode != (IsExchange(r) ? Codes.CurrencyMode.ExchangeRate : Codes.CurrencyMode.Fixed)
        || (IsExchange(r) && (a.SecondaryCurrencyCode != r.SecondaryCurrencyCode || a.ExchangeRate != r.ExchangeRate));

    private async Task EnsureTypeAsync(Guid companyId, string type, string field, CancellationToken ct)
    {
        var actual = await db.Companies.IgnoreQueryFilters([QueryFilters.Tenant])
            .Where(c => c.CompanyId == companyId).Select(c => c.CompanyType!.Code).FirstOrDefaultAsync(ct);
        if (actual is null)
            throw new ValidationException(new Dictionary<string, string[]> { [field] = ["Company not found."] });
        if (actual != type)
            throw new BusinessRuleException("wrong_company_type", $"The company in {field} must be of type {type}.");
    }

    /// <summary>Spec 7.4: una sola alianza activa por par operadora-reservante en un mismo periodo.</summary>
    private async Task EnsureNoOverlapAsync(Guid operatorId, Guid reservantId, DateOnly start, DateOnly end, Guid? exceptId, string[] statuses, CancellationToken ct)
    {
        var overlaps = await db.Alliances.IgnoreQueryFilters([QueryFilters.Tenant]).AnyAsync(a =>
            a.OperatorCompanyId == operatorId && a.ReservantCompanyId == reservantId && statuses.Contains(a.AllianceStatus!.Code)
            && a.AllianceId != exceptId && a.StartDate <= end && start <= a.EndDate, ct);
        if (overlaps)
            throw new ConflictException("alliance_overlap", "These companies already have an active or pending alliance for those dates.");
    }
}
