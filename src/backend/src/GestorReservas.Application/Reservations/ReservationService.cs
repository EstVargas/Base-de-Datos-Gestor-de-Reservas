using System.Globalization;
using GestorReservas.Application.Abstractions;
using GestorReservas.Application.Common;
using GestorReservas.Application.Settlements;
using GestorReservas.Application.Tours;
using GestorReservas.Domain.Common;
using GestorReservas.Domain.Entities;
using GestorReservas.Domain.Rules;
using Microsoft.EntityFrameworkCore;
using static GestorReservas.Domain.Common.Codes.Reservation;

namespace GestorReservas.Application.Reservations;

/// <summary>La web de la que llega una reserva y su precio por persona (null: el del tour). LinkAsync corre en la misma transacción, así nunca queda una reserva sin su origen.</summary>
public sealed record WebsiteOrigin(string SiteName, decimal? UnitPrice, string? CurrencyCode, Func<Reservation, CancellationToken, Task> LinkAsync);

/// <summary>Reservas y participantes (spec 2.5 a 2.10, 4.10, 4.11, 6.1).</summary>
public sealed class ReservationService(
    IAppDbContext db, IUnitOfWork uow, ICurrentUser user, Catalogs catalogs, NotificationQueue notifications, IClock clock)
{
    public const int MaxParticipants = 100;

    // ---------- Consultas ----------

    /// <summary>Las dos empresas de la alianza ven la reserva. Una directa (sin alianza) solo la ve la operadora.</summary>
    public async Task<PagedResult<ReservationSummary>> ListAsync(
        DateOnly? from, DateOnly? to, string? status, Guid? tourId, PageQuery page, CancellationToken ct)
    {
        var q = db.Reservations.AsQueryable();
        if (from is { } f) q = q.Where(r => r.TourDate >= f);
        if (to is { } t) q = q.Where(r => r.TourDate <= t);
        if (!string.IsNullOrWhiteSpace(status)) q = q.Where(r => r.ReservationStatus!.Code == status.ToUpper());
        if (tourId is { } tid) q = q.Where(r => r.TourSchedule!.TourId == tid);

        var total = await q.CountAsync(ct);
        var rows = await q.OrderBy(r => r.TourDate).ThenBy(r => r.TourSchedule!.StartTime)
            .Skip(page.Skip).Take(page.SafeSize)
            .Select(r => new
            {
                r.ReservationId, Status = r.ReservationStatus!.Code, r.TourDate, r.TourSchedule!.StartTime,
                r.TourSchedule.TourId, TourName = r.TourSchedule.Tour!.Name,
                OperatorName = r.TourSchedule.Tour.OperatorCompany!.CommercialName,
                ReservantName = r.AllianceId == null ? null : r.Alliance!.ReservantCompany!.CommercialName,
                BranchName = r.Branch!.Name, r.NumberOfParticipants, r.PriceSnapshot, r.CurrencyCode, r.CreatedAt, r.PaymentMode,
                WebsiteId = r.WebsiteBooking != null ? (Guid?)r.WebsiteBooking.WebsiteConnectionId : null,
                r.PickupType, r.PickupAddress, r.PickupNotes, r.PickupTime, OperatorAddress = r.TourSchedule.Tour.OperatorCompany!.Address,
            }).ToListAsync(ct);

        var ids = rows.Select(r => r.ReservationId).ToList();
        var ledger = await Ledger.Rows(db.Reservations.Where(r => ids.Contains(r.ReservationId))).ToDictionaryAsync(r => r.ReservationId, ct);
        var sites = await WebsiteNamesAsync(rows.Select(r => r.WebsiteId), ct);

        var items = rows.Select(r => new ReservationSummary(r.ReservationId, r.Status, r.TourDate, Time(r.StartTime), r.TourId, r.TourName,
            r.OperatorName, r.ReservantName, r.BranchName, r.NumberOfParticipants, r.PriceSnapshot * r.NumberOfParticipants,
            r.CurrencyCode, r.CreatedAt, Pickup(r.PickupType, r.PickupAddress, r.PickupNotes, r.PickupTime, r.OperatorAddress), r.PaymentMode,
            ledger[r.ReservationId].OperatorCollects, r.WebsiteId is { } w ? sites.GetValueOrDefault(w) : null, ledger[r.ReservationId].PaidOnline)).ToList();
        return new(items, total, page.SafePage, page.SafeSize);
    }

    public async Task<ReservationDto> GetAsync(Guid id, CancellationToken ct)
    {
        var r = await db.Reservations
            .Include(x => x.ReservationStatus)
            .Include(x => x.Alliance!).ThenInclude(a => a.ReservantCompany)
            .Include(x => x.Branch)
            .Include(x => x.TourSchedule!).ThenInclude(s => s.Tour!).ThenInclude(t => t.OperatorCompany)
            .Include(x => x.Participants)
            .Include(x => x.Settlement)
            .Include(x => x.WebsiteBooking)
            .FirstOrDefaultAsync(x => x.ReservationId == id, ct) ?? throw new NotFoundException("Reservation");

        var statusCodes = await db.ReservationStatuses.ToDictionaryAsync(s => s.Id, s => s.Code, ct);
        var history = await db.ReservationStatusHistories.Where(h => h.ReservationId == id).OrderBy(h => h.ChangedAt).ToListAsync(ct);

        var start = OperationRules.StartUtc(r.TourDate, r.TourSchedule!.StartTime, r.TimeZoneId);
        var status = r.ReservationStatus!.Code;
        var operatorCompany = r.TourSchedule.Tour!.OperatorCompany!;
        var web = r.WebsiteBooking;
        var site = web is null ? null : (await WebsiteNamesAsync([web.WebsiteConnectionId], ct)).GetValueOrDefault(web.WebsiteConnectionId);
        return new ReservationDto(
            r.ReservationId, status, r.AllianceId,
            r.TourSchedule.TourId, r.TourSchedule.Tour.Name, r.TourScheduleId, r.TourDate, Time(r.TourSchedule.StartTime), r.TimeZoneId,
            operatorCompany.CompanyId, operatorCompany.CommercialName,
            r.Alliance?.ReservantCompanyId, r.Alliance?.ReservantCompany!.CommercialName, r.BranchId, r.Branch!.Name,
            r.NumberOfParticipants, r.PriceSnapshot, r.PriceSnapshot * r.NumberOfParticipants, r.CurrencyCode,
            r.CommissionTypeSnapshot, r.CommissionValueSnapshot, r.CommissionAmountSnapshot, r.CommissionCurrencyCode,
            r.ConfirmationDate, r.CancellationDate, r.CancellationReason, r.CreatedAt,
            ReservationStatusMachine.Editable.Contains(status) && WindowOpen(r, start),
            r.Participants.OrderBy(p => p.LastName).ThenBy(p => p.FirstName)
                .Select(p => new ParticipantDto(p.ParticipantId, p.FirstName, p.LastName, p.Email, p.Phone, p.Notes)).ToList(),
            history.Select(h => new StatusHistoryDto(
                h.PreviousStatusId is { } prev ? statusCodes.GetValueOrDefault(prev) : null,
                statusCodes.GetValueOrDefault(h.NewStatusId, "?"), h.ChangedAt, h.ChangedBy, h.Notes)).ToList(),
            Pickup(r.PickupType, r.PickupAddress, r.PickupNotes, r.PickupTime, operatorCompany.Address),
            r.TourSchedule.Tour.OffersPickup, operatorCompany.Address, r.Branch.Address,
            PaymentOf(r, status), user.IsSuperAdmin || user.CompanyId == BookingCompanyId(r),
            web is null ? null : new ReservationWebsiteDto(site ?? "", web.ExternalReference, web.PaidAmount),
            await TourPriceAsync(r, status, ct));
    }

    /// <summary>Por confirmar y con un precio de la web distinto al del tour: la operadora debe saberlo antes de aceptarla.</summary>
    private async Task<TourPriceDto?> TourPriceAsync(Reservation r, string status, CancellationToken ct)
    {
        var s = r.TourSchedule!;
        if (status != Requested || (s.CurrentPrice == r.PriceSnapshot && s.CurrencyCode == r.CurrencyCode)) return null;
        var fromWeb = await db.WebsiteBookings.IgnoreQueryFilters([QueryFilters.Tenant]).AnyAsync(b => b.ReservationId == r.ReservationId, ct);
        return fromWeb ? new(s.CurrentPrice, s.CurrencyCode) : null;
    }

    /// <summary>Incluye las webs eliminadas: la reserva sigue diciendo de dónde vino.</summary>
    private async Task<Dictionary<Guid, string>> WebsiteNamesAsync(IEnumerable<Guid?> ids, CancellationToken ct)
    {
        var wanted = ids.OfType<Guid>().Distinct().ToList();
        return wanted.Count == 0 ? [] : await db.WebsiteConnections.IgnoreQueryFilters([QueryFilters.SoftDelete])
            .Where(c => wanted.Contains(c.WebsiteConnectionId)).ToDictionaryAsync(c => c.WebsiteConnectionId, c => c.Name, ct);
    }

    private ReservationPaymentDto PaymentOf(Reservation r, string status)
    {
        var row = new LedgerRow(r.ReservationId, r.AllianceId, status, r.PaymentMode, r.TourDate, r.PriceSnapshot, r.NumberOfParticipants,
            r.CurrencyCode, r.CommissionAmountSnapshot, r.PenaltyPercent, r.ChargedAmount, r.SettlementId, r.Settlement?.Status, r.CommissionOverride,
            r.SettlementCurrencyCode, r.ExchangeRateSnapshot, r.WebsiteBooking?.PaidAmount);
        var final = PaymentRules.Settleable.Contains(status) || status == Rejected;
        var balance = final ? row.Balance : null;
        var operatorSide = user.IsSuperAdmin || user.CompanyId == OperatorId(r);
        return new ReservationPaymentDto(
            r.PaymentMode, row.OperatorCollects,
            PolicyInfo(CancellationPolicy.FromJson(r.CancellationPolicySnapshot)),
            r.PenaltyPercent, final ? row.Charged : null, r.ChargeAdjustmentReason,
            balance?.Commission, r.CommissionOverride is not null, balance?.OperatorOwes, balance?.ReservantOwes,
            r.SettlementId, r.Settlement?.Status,
            operatorSide && PaymentRules.Settleable.Contains(status) && r.SettlementId is null);
    }

    private static CancellationPolicyInfo PolicyInfo(CancellationPolicy p) =>
        new(p.NoShowPenaltyPercent, p.Rules.Select(x => new CancellationRuleInfo(x.MinHoursBefore, x.PenaltyPercent)).ToList());

    /// <summary>Condiciones para reservar un horario en una fecha desde una sucursal: comisión, crédito y política de cancelación.</summary>
    public async Task<BookingTermsDto> TermsAsync(Guid tourScheduleId, DateOnly tourDate, Guid? branchId, CancellationToken ct)
    {
        var schedule = await db.TourSchedules.Include(s => s.Tour!).ThenInclude(t => t.CancellationRules)
            .FirstOrDefaultAsync(s => s.TourScheduleId == tourScheduleId, ct) ?? throw new NotFoundException("Schedule");
        var branch = await ResolveBranchAsync(branchId, schedule.Tour!.OperatorCompanyId, ct);
        if (IsDirect(branch))
            return new BookingTermsDto(null, schedule.CurrentPrice, schedule.CurrencyCode, NoCommission.Type, 0, schedule.CurrencyCode, false,
                [Codes.PaymentMode.FullAtTour], 1m, false, null, 0, null, schedule.CurrencyCode, PolicyInfo(PolicyOf(schedule.Tour)));
        var alliance = await FindAllianceAsync(schedule.Tour.OperatorCompanyId, branch.CompanyId, tourDate, ct);
        var commission = await CommissionForAsync(alliance, schedule.TourId, schedule.CurrencyCode, ct);
        var used = await Ledger.CreditUsedAsync(db, alliance.AllianceId, alliance.CurrencyCode, null, ct);
        return new BookingTermsDto(
            alliance.AllianceId, schedule.CurrentPrice, schedule.CurrencyCode,
            commission.Type, commission.Value, commission.Currency, commission.TourSpecific,
            AllowedModes(alliance, schedule.CurrencyCode, commission.Currency, commission.Rate), commission.Rate,
            alliance.CreditEnabled, alliance.CreditLimit, used,
            alliance.CreditLimit is { } limit ? Math.Max(0, limit - used) : null, alliance.CurrencyCode,
            PolicyInfo(PolicyOf(schedule.Tour)));
    }

    /// <summary>
    /// Para quién puede reservar la operadora en una fecha: sus sucursales activas (reserva directa) y las empresas con
    /// alianza activa y vigente ese día. El operador no tiene company.view, por eso no usa las rutas de empresas.
    /// </summary>
    public async Task<BookingPartiesDto> BookingPartiesAsync(DateOnly tourDate, CancellationToken ct)
    {
        var companyId = user.CompanyId;
        var partners = await db.Alliances.AsNoTracking()
            .Where(a => a.OperatorCompanyId == companyId && a.AllianceStatus!.Code == Codes.Status.Active
                && a.StartDate <= tourDate && tourDate <= a.EndDate && a.ReservantCompany!.CompanyStatus!.Code == Codes.Status.Active)
            .OrderBy(a => a.ReservantCompany!.CommercialName)
            .Select(a => new { a.AllianceId, a.ReservantCompanyId, a.ReservantCompany!.CommercialName }).ToListAsync(ct);
        var companyIds = partners.Select(p => (Guid?)p.ReservantCompanyId).Append(companyId).ToList();
        var branches = (await db.Branches.AsNoTracking()
                .Where(b => companyIds.Contains(b.CompanyId) && b.BranchStatus!.Code == Codes.Status.Active)
                .OrderBy(b => b.Name).Select(b => new { b.CompanyId, b.BranchId, b.Name, b.Address }).ToListAsync(ct))
            .ToLookup(b => (Guid?)b.CompanyId, b => new BookingBranchDto(b.BranchId, b.Name, b.Address));
        return new(branches[companyId].ToList(),
            partners.Select(p => new BookingPartnerDto(p.AllianceId, p.ReservantCompanyId, p.CommercialName, branches[p.ReservantCompanyId].ToList())).ToList());
    }

    /// <summary>Si el cliente llega por su cuenta, la dirección que se muestra es la de la oficina de la operadora.</summary>
    private static PickupDto Pickup(string? type, string? address, string? notes, TimeOnly? time, string? operatorAddress) =>
        new(type, type == Codes.Pickup.OwnWay ? operatorAddress : address, notes, time is { } t ? Time(t) : null, NeedsPickupTime(type));

    /// <summary>Hay que recoger al cliente, así que la operadora pone la hora al confirmar.</summary>
    public static bool NeedsPickupTime(string? pickupType) => pickupType is Codes.Pickup.Branch or Codes.Pickup.Custom;

    // ---------- Crear ----------

    /// <summary>
    /// La reservante crea la reserva y la operadora la confirma. Desde 2026-12-29 también la crea la operadora: directa
    /// (sin alianza ni comisión) o a nombre de una empresa aliada, con su contrato. Esas quedan confirmadas al crearlas.
    /// </summary>
    public Task<ReservationDto> CreateAsync(CreateReservationRequest req, CancellationToken ct) => CreateAsync(req, null, ct);

    /// <param name="web">Si llegó de una web conectada (bloque 12). Sin la hora de pick up queda Solicitada, y la operadora la pone al confirmar.</param>
    public async Task<ReservationDto> CreateAsync(CreateReservationRequest req, WebsiteOrigin? web, CancellationToken ct)
    {
        ValidateParticipants(req.Participants);

        var target = await LoadBookableScheduleAsync(req.TourScheduleId, req.TourDate, ct);
        var branch = await ResolveBranchAsync(req.BranchId, target.OperatorCompanyId, ct);
        var alliance = IsDirect(branch) ? null : await FindAllianceAsync(target.OperatorCompanyId, branch.CompanyId, req.TourDate, ct);
        var pickup = ResolvePickup(req.Pickup, target.Schedule.Tour!, branch);
        var count = req.Participants.Count;
        var byOperator = alliance is null || user.CompanyId == target.OperatorCompanyId;
        var confirmed = byOperator && (web is null || !NeedsPickupTime(pickup.Type) || !string.IsNullOrWhiteSpace(req.PickupTime));
        TimeOnly? pickupTime = confirmed && NeedsPickupTime(pickup.Type) ? ParsePickupTime(req.PickupTime, target.Schedule.StartTime) : null;
        // Una reserva de una web entra con el precio que vio el cliente ahí (Esteban, 2026-12-30); la comisión se calcula sobre ese precio.
        var price = web?.UnitPrice ?? target.Schedule.CurrentPrice;
        var currency = web?.UnitPrice is null ? target.Schedule.CurrencyCode : web.CurrencyCode ?? target.Schedule.CurrencyCode;
        var commission = alliance is null
            ? NoCommission with { Currency = currency }
            : await CommissionForAsync(alliance, target.Schedule.TourId, currency, ct);
        var commissionAmount = OperationRules.Commission(commission.Type, commission.Value, price, count);
        var mode = NormalizeMode(req.PaymentMode) ?? Codes.PaymentMode.FullAtTour;
        var policy = await db.TourCancellationRules.Where(x => x.TourId == target.Schedule.TourId).ToListAsync(ct);

        var id = await uow.InTransactionAsync(async tct =>
        {
            await uow.LockScheduleAsync(target.Schedule.TourScheduleId, tct);
            await EnsureSeatsAsync(target.Schedule, req.TourDate, count, null, tct);
            if (alliance is null)
                EnsureDirectMode(mode);
            else
            {
                await uow.LockAllianceAsync(alliance.AllianceId, tct);
                await EnsurePaymentModeAsync(mode, alliance, currency, commission.Currency, commission.Rate,
                    price * count, commissionAmount, null, tct);
            }
            var status = confirmed ? Confirmed : Requested;

            var reservation = new Reservation
            {
                ReservationId = Guid.CreateVersion7(),
                AllianceId = alliance?.AllianceId,
                BranchId = branch.BranchId,
                TourScheduleId = target.Schedule.TourScheduleId,
                TourDate = req.TourDate,
                TimeZoneId = target.TimeZoneId,
                ReservationStatusId = await catalogs.IdAsync<ReservationStatus>(status, tct),
                ConfirmationDate = confirmed ? clock.UtcNow : null,
                NumberOfParticipants = count,
                // Spec 2.10: precio y comisión se copian al reservar y no cambian después.
                PriceSnapshot = price,
                CurrencyCode = currency,
                // Comisión del tour en esta alianza si existe; si no, la general de la alianza.
                CommissionTypeSnapshot = commission.Type,
                CommissionValueSnapshot = commission.Value,
                CommissionAmountSnapshot = commissionAmount,
                CommissionCurrencyCode = commission.Currency,
                PaymentMode = mode,
                CancellationPolicySnapshot = PolicyOf(target.Schedule.Tour!, policy).ToJson(),
                // Se liquida en la moneda de la alianza, con el tipo de cambio de hoy.
                SettlementCurrencyCode = alliance?.CurrencyCode ?? currency,
                ExchangeRateSnapshot = commission.Rate,
                PickupType = pickup.Type,
                PickupAddress = pickup.Address,
                PickupNotes = pickup.Notes,
                PickupTime = pickupTime,
            };
            db.Reservations.Add(reservation);
            AddParticipants(reservation.ReservationId, req.Participants);
            await AddHistoryAsync(reservation.ReservationId, null, status, web is not null ? WebNote(web, alliance is null, target.Schedule) : alliance is not null && byOperator ? "Creada por la operadora." : null, tct);
            if (!confirmed)
                await notifications.QueueAsync(reservation.ReservationId, NotificationEvents.Created, target.OperatorEmail, tct);
            else if (alliance is not null)
                await notifications.QueueAsync(reservation.ReservationId, NotificationEvents.Confirmed, branch.Email ?? branch.Company!.Email, tct);
            if (confirmed)
                await notifications.QueueAsync(reservation.ReservationId, NotificationEvents.CustomerConfirmed, req.Participants.Select(p => p.Email), tct);
            await db.SaveChangesAsync(tct);
            if (web is not null)
                await web.LinkAsync(reservation, tct);
            return reservation.ReservationId;
        }, ct);

        return await GetAsync(id, ct);
    }

    /// <summary>La operadora ve el historial: en una reserva de su aliada no se le dice de qué web llegó, pero sí si el precio es otro.</summary>
    private static string WebNote(WebsiteOrigin web, bool direct, TourSchedule s)
    {
        var note = direct ? $"Recibida de la web {web.SiteName}." : "Recibida de la web de la reservante.";
        if (web.UnitPrice is not { } price) return note + " La web no mandó un precio: se usó el del tour.";
        var currency = web.CurrencyCode ?? s.CurrencyCode;
        return price == s.CurrentPrice && currency == s.CurrencyCode ? note : string.Create(CultureInfo.InvariantCulture,
            $"{note} Precio de la web: {currency} {price:0.00} por persona; el del tour era {s.CurrencyCode} {s.CurrentPrice:0.00}.");
    }

    // ---------- Modificar ----------

    /// <summary>
    /// Spec 2.8: solo con más de 48 horas antes del inicio. Si una reserva confirmada cambia de fecha, horario o cantidad,
    /// vuelve a Solicitada para que la operadora la confirme otra vez. El precio y la comisión por persona no cambian.
    /// Una directa la cambia la operadora hasta que empiece el tour, y solo vuelve a Solicitada si falta otra vez la hora de pick up.
    /// </summary>
    public async Task<ReservationDto> UpdateAsync(Guid id, UpdateReservationRequest req, CancellationToken ct)
    {
        ValidateParticipants(req.Participants);
        var reservation = await LoadAsync(id, ct);
        EnsureBookingSide(reservation);
        var status = reservation.ReservationStatus!.Code;
        if (!ReservationStatusMachine.Editable.Contains(status))
            throw new BusinessRuleException("not_editable", $"A reservation in status {status} can't be changed.");
        var currentStart = OperationRules.StartUtc(reservation.TourDate, reservation.TourSchedule!.StartTime, reservation.TimeZoneId);
        if (!WindowOpen(reservation, currentStart))
            throw reservation.AllianceId is null
                ? new BusinessRuleException("already_started", "The tour already started.")
                : new BusinessRuleException("modification_window_closed", "Reservations can only be changed more than 48 hours before the tour starts.");

        var target = await LoadBookableScheduleAsync(req.TourScheduleId, req.TourDate, ct);
        if (target.Schedule.TourId != reservation.TourSchedule.TourId)
            throw new BusinessRuleException("different_tour", "A reservation can only move to another schedule of the same tour. Create a new reservation instead.");
        if (reservation.Alliance is not null && req.TourDate != reservation.TourDate)
            await FindAllianceAsync(target.OperatorCompanyId, reservation.Alliance.ReservantCompanyId, req.TourDate, ct);

        var count = req.Participants.Count;
        var pickup = req.Pickup is null
            ? new ResolvedPickup(reservation.PickupType, reservation.PickupAddress, reservation.PickupNotes)
            : ResolvePickup(req.Pickup, target.Schedule.Tour!, reservation.Branch!);
        var pickupChanged = pickup.Type != reservation.PickupType || pickup.Address != reservation.PickupAddress;
        var mode = NormalizeMode(req.PaymentMode) ?? reservation.PaymentMode;
        var newCommission = OperationRules.Commission(
            reservation.CommissionTypeSnapshot, reservation.CommissionValueSnapshot, reservation.PriceSnapshot, count);
        var scheduleChanged = req.TourDate != reservation.TourDate || req.TourScheduleId != reservation.TourScheduleId;
        // Otro lugar u otra fecha u horario: la hora de pick up hay que confirmarla otra vez.
        var bookingChanged = scheduleChanged || pickupChanged || count != reservation.NumberOfParticipants;

        await uow.InTransactionAsync(async tct =>
        {
            await uow.LockScheduleAsync(target.Schedule.TourScheduleId, tct);
            await EnsureSeatsAsync(target.Schedule, req.TourDate, count, reservation.ReservationId, tct);
            if (reservation.Alliance is not { } alliance)
                EnsureDirectMode(mode);
            else
            {
                await uow.LockAllianceAsync(alliance.AllianceId, tct);
                await EnsurePaymentModeAsync(mode, alliance, reservation.CurrencyCode, reservation.CommissionCurrencyCode,
                    (reservation.SettlementCurrencyCode ?? reservation.CurrencyCode) == alliance.CurrencyCode ? reservation.ExchangeRateSnapshot ?? 1m : null,
                    reservation.PriceSnapshot * count, newCommission, reservation.ReservationId, tct);
            }

            reservation.TourScheduleId = req.TourScheduleId;
            reservation.TourDate = req.TourDate;
            reservation.NumberOfParticipants = count;
            reservation.PickupType = pickup.Type;
            reservation.PickupAddress = pickup.Address;
            reservation.PickupNotes = pickup.Notes;
            if (scheduleChanged || pickupChanged)
                reservation.PickupTime = null;
            reservation.CommissionAmountSnapshot = newCommission;
            reservation.PaymentMode = mode;

            foreach (var p in reservation.Participants) db.Participants.Remove(p);
            AddParticipants(reservation.ReservationId, req.Participants);

            var direct = reservation.AllianceId is null;
            if (status == Confirmed && (direct ? NeedsPickupTime(reservation.PickupType) && reservation.PickupTime is null : bookingChanged))
            {
                reservation.ReservationStatusId = await catalogs.IdAsync<ReservationStatus>(Requested, tct);
                reservation.ConfirmationDate = null;
                await AddHistoryAsync(reservation.ReservationId, Confirmed, Requested,
                    direct ? "La operadora la cambió; falta poner otra vez la hora de pick up." : "Changed by the reservant; needs confirmation again.", tct);
            }
            if (!direct) // en una directa la cambió la misma operadora
                await notifications.QueueAsync(reservation.ReservationId, NotificationEvents.Modified, target.OperatorEmail, tct);
            else if (status == Confirmed && reservation.ConfirmationDate is not null && bookingChanged) // sigue confirmada: el cliente recibe los datos nuevos
                await notifications.QueueAsync(reservation.ReservationId, NotificationEvents.CustomerConfirmed, req.Participants.Select(p => p.Email), tct);
            await db.SaveChangesAsync(tct);
            return true;
        }, ct);

        return await GetAsync(id, ct);
    }

    // ---------- Cambios de estado (spec 6.1) ----------

    /// <summary>Si hay que recoger al cliente, la operadora confirma con la hora del pick up (bloque 9).</summary>
    public Task<ReservationDto> ConfirmAsync(Guid id, ConfirmRequest? req, CancellationToken ct) =>
        TransitionAsync(id, Confirmed, operatorSide: true, null, async r =>
        {
            if (NeedsPickupTime(r.PickupType))
                r.PickupTime = ParsePickupTime(req?.PickupTime, r.TourSchedule!.StartTime);
            r.ConfirmationDate = clock.UtcNow;
            await notifications.QueueAsync(r.ReservationId, NotificationEvents.Confirmed, ReservantEmail(r), ct);
            await NotifyCustomerAsync(r, NotificationEvents.CustomerConfirmed, ct);
        }, ct);

    /// <summary>La operadora cambia la hora de pick up de una reserva ya confirmada. Se avisa a la reservante y al cliente, que ya tenía la hora anterior.</summary>
    public async Task<ReservationDto> SetPickupTimeAsync(Guid id, PickupTimeRequest req, CancellationToken ct)
    {
        var r = await LoadAsync(id, ct);
        EnsureOperatorSide(r);
        if (r.ReservationStatus!.Code != Confirmed)
            throw new BusinessRuleException("not_confirmed", "The pick-up time is set when confirming. This reservation isn't confirmed.");
        if (!NeedsPickupTime(r.PickupType))
            throw new BusinessRuleException("no_pickup", "This reservation has no pick-up: the customer goes to the operator's office.");
        if (OperationRules.StartUtc(r.TourDate, r.TourSchedule!.StartTime, r.TimeZoneId) <= clock.UtcNow)
            throw new BusinessRuleException("already_started", "The tour already started.");
        r.PickupTime = ParsePickupTime(req.PickupTime, r.TourSchedule.StartTime);
        await notifications.QueueAsync(r.ReservationId, NotificationEvents.Modified, ReservantEmail(r), ct);
        await NotifyCustomerAsync(r, NotificationEvents.CustomerPickupChanged, ct);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public Task<ReservationDto> RejectAsync(Guid id, ReasonRequest req, CancellationToken ct)
    {
        RequireReason(req);
        return TransitionAsync(id, Rejected, operatorSide: true, req.Reason, r =>
        {
            r.ChargedAmount = 0;
            return notifications.QueueAsync(r.ReservationId, NotificationEvents.Rejected, ReservantEmail(r), ct);
        }, ct);
    }

    /// <summary>La reservante (o la operadora, si es directa) cancela antes del inicio. El cupo se libera de inmediato (spec 2.9).</summary>
    public Task<ReservationDto> CancelAsync(Guid id, ReasonRequest req, CancellationToken ct)
    {
        RequireReason(req);
        return TransitionAsync(id, Cancelled, operatorSide: false, req.Reason, async r =>
        {
            var start = OperationRules.StartUtc(r.TourDate, r.TourSchedule!.StartTime, r.TimeZoneId);
            if (start <= clock.UtcNow)
                throw new BusinessRuleException("already_started", "The tour already started. The operator marks it as completed or no-show.");
            // El cargo sale de la política copiada al reservar, según las horas que faltaban al cancelar.
            r.PenaltyPercent = CancellationPolicy.FromJson(r.CancellationPolicySnapshot).PenaltyFor((start - clock.UtcNow).TotalHours);
            r.ChargedAmount = PaymentRules.DefaultCharge(Cancelled, r.PriceSnapshot * r.NumberOfParticipants, r.PenaltyPercent);
            r.CancellationDate = clock.UtcNow;
            r.CancellationReason = req.Reason!.Trim();
            if (r.AllianceId is not null) // una directa la cancela la misma operadora
                await notifications.QueueAsync(r.ReservationId, NotificationEvents.Cancelled,
                    [r.TourSchedule.Tour!.OperatorCompany!.Email, ReservantEmail(r)], ct);
            await NotifyCustomerAsync(r, NotificationEvents.CustomerCancelled, ct);
        }, ct);
    }

    public Task<ReservationDto> CompleteAsync(Guid id, CancellationToken ct) =>
        TransitionAsync(id, Completed, operatorSide: true, null, async r =>
        {
            await EnsureStarted(r);
            r.ChargedAmount = r.PriceSnapshot * r.NumberOfParticipants;
        }, ct);

    public Task<ReservationDto> NoShowAsync(Guid id, ReasonRequest req, CancellationToken ct) =>
        TransitionAsync(id, NoShow, operatorSide: true, req.Reason, async r =>
        {
            await EnsureStarted(r);
            r.PenaltyPercent = CancellationPolicy.FromJson(r.CancellationPolicySnapshot).NoShowPenaltyPercent;
            r.ChargedAmount = PaymentRules.DefaultCharge(NoShow, r.PriceSnapshot * r.NumberOfParticipants, r.PenaltyPercent);
            await notifications.QueueAsync(r.ReservationId, NotificationEvents.NoShow, ReservantEmail(r), ct);
            await NotifyCustomerAsync(r, NotificationEvents.CustomerNoShow, ct);
        }, ct);

    /// <summary>
    /// Un administrador de la operadora corrige lo que pagó el cliente al final (por ejemplo, un cargo de cancelación
    /// negociado) y, si quiere, la comisión (por ejemplo, sin comisión). Lo exige commission.update, que tienen el
    /// administrador de empresa y el Super Admin, no el operador. Solo mientras la reserva no esté en una liquidación;
    /// queda en la auditoría y la reservante lo ve en la reserva.
    /// </summary>
    public async Task<ReservationDto> AdjustChargeAsync(Guid id, ChargeRequest req, CancellationToken ct)
    {
        new Validator().Required(req.Reason, "reason", 500).Check(req.Amount >= 0, "amount", "Can't be negative.").ThrowIfInvalid();
        var r = await LoadAsync(id, ct);
        EnsureOperatorSide(r);
        var status = r.ReservationStatus!.Code;
        if (!PaymentRules.Settleable.Contains(status))
            throw new BusinessRuleException("not_final", "Only completed, no-show or cancelled reservations have a final charge.");
        if (r.SettlementId is not null)
            throw new BusinessRuleException("in_settlement", "This reservation is in a settlement. Reject the settlement first to change it.");
        var total = r.PriceSnapshot * r.NumberOfParticipants;
        if (req.Amount > total)
            throw new ValidationException(new Dictionary<string, string[]> { ["amount"] = [$"Can't be more than the total ({total:0.00})."] });
        if (req.Commission is { } c && (c < 0 || c > req.Amount))
            throw new ValidationException(new Dictionary<string, string[]> { ["commission"] = ["Must be between 0 and the amount charged."] });
        if (r.AllianceId is null && req.Commission > 0)
            throw new ValidationException(new Dictionary<string, string[]> { ["commission"] = ["A direct reservation has no commission."] });
        r.ChargedAmount = req.Amount;
        r.CommissionOverride = req.Commission;
        r.ChargeAdjustmentReason = req.Reason!.Trim();
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    private async Task<ReservationDto> TransitionAsync(
        Guid id, string to, bool operatorSide, string? notes, Func<Reservation, Task> apply, CancellationToken ct)
    {
        var reservation = await LoadAsync(id, ct);
        if (operatorSide) EnsureOperatorSide(reservation); else EnsureBookingSide(reservation);

        var from = reservation.ReservationStatus!.Code;
        if (!ReservationStatusMachine.CanTransition(from, to))
            throw new BusinessRuleException("invalid_transition", $"A reservation can't go from {from} to {to}.");

        await apply(reservation);
        reservation.ReservationStatusId = await catalogs.IdAsync<ReservationStatus>(to, ct);
        await AddHistoryAsync(reservation.ReservationId, from, to, notes, ct);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    // ---------- Ayudantes ----------

    private sealed record ResolvedPickup(string? Type, string? Address, string? Notes);

    /// <summary>
    /// Bloque 9. Tour sin pick up: el cliente llega por su cuenta. Con pick up: BRANCH copia la dirección de la sucursal,
    /// CUSTOM usa la que se escribe y OWN_WAY no recoge.
    /// </summary>
    private static ResolvedPickup ResolvePickup(PickupRequest? req, Tour tour, Branch branch)
    {
        var type = req?.Type?.Trim().ToUpperInvariant();
        var notes = string.IsNullOrWhiteSpace(req?.Notes) ? null : req.Notes.Trim();
        if (!tour.OffersPickup)
        {
            if (type is not null and not Codes.Pickup.OwnWay)
                throw new BusinessRuleException("pickup_not_offered", "This tour doesn't include pick-up. The customer goes to the operator's office.");
            return new ResolvedPickup(Codes.Pickup.OwnWay, null, null);
        }

        new Validator()
            .Check(type is not null && Codes.Pickup.All.Contains(type), "pickup.type", "Pick where to pick up the customer: BRANCH, CUSTOM or OWN_WAY.")
            .Check(type != Codes.Pickup.Custom || !string.IsNullOrWhiteSpace(req?.Address), "pickup.address", "Required.")
            .MaxLength(req?.Address, "pickup.address", 500)
            .MaxLength(notes, "pickup.notes", 500)
            .ThrowIfInvalid();

        if (type == Codes.Pickup.Branch && IsDirect(branch))
            throw new BusinessRuleException("pickup_branch_not_allowed", "A direct reservation has no partner branch. Write the pick-up address.");

        return type switch
        {
            Codes.Pickup.Branch => string.IsNullOrWhiteSpace(branch.Address)
                ? throw new BusinessRuleException("branch_without_address", "This branch has no address yet. Add it to the branch, or write the pick-up address.")
                : new ResolvedPickup(type, branch.Address.Trim(), notes),
            Codes.Pickup.Custom => new ResolvedPickup(type, req!.Address!.Trim(), notes),
            _ => new ResolvedPickup(Codes.Pickup.OwnWay, null, notes),
        };
    }

    /// <summary>HH:mm, antes de la hora de inicio del tour.</summary>
    private static TimeOnly ParsePickupTime(string? value, TimeOnly tourStart)
    {
        var ok = TimeOnly.TryParseExact(value?.Trim() ?? "", ["HH:mm", "HH:mm:ss"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var time);
        new Validator()
            .Check(ok, "pickupTime", "Write the pick-up time as HH:mm, like 07:15.")
            .Check(!ok || time < tourStart, "pickupTime", $"The pick-up must be before the tour starts ({Time(tourStart)}).")
            .ThrowIfInvalid();
        return time;
    }

    private sealed record CommissionTerms(string Type, decimal Value, string Currency, bool TourSpecific, decimal Rate);

    /// <summary>Reserva directa: no hay reservante a quien pagarle comisión.</summary>
    private static readonly CommissionTerms NoCommission = new("PERCENTAGE", 0m, "", false, 1m);

    /// <summary>
    /// La comisión del tour en la alianza si existe; si no, la general. Un monto FIXED está en la moneda de la alianza y
    /// se pasa a la moneda del tour con el tipo de cambio, así la comisión siempre queda en la moneda del tour.
    /// </summary>
    private async Task<CommissionTerms> CommissionForAsync(Alliance alliance, Guid tourId, string tourCurrency, CancellationToken ct)
    {
        var rate = RateOrThrow(alliance, tourCurrency);
        var specific = await db.AllianceTourCommissions.IgnoreQueryFilters([QueryFilters.Tenant])
            .FirstOrDefaultAsync(c => c.AllianceId == alliance.AllianceId && c.TourId == tourId, ct);
        var type = specific?.CommissionType ?? alliance.CommissionType;
        var value = specific?.CommissionValue ?? alliance.CommissionValue;
        if (type == "FIXED" && rate != 1m) value = Math.Round(value / rate, 2, MidpointRounding.AwayFromZero);
        return new(type, value, tourCurrency, specific is not null, rate);
    }

    /// <summary>Moneda de la alianza (decisión 2026-12-10): FIXED solo acepta tours en su moneda; EXCHANGE_RATE también la secundaria.</summary>
    private static decimal RateOrThrow(Alliance alliance, string tourCurrency) =>
        PaymentRules.RateFor(alliance.CurrencyMode, alliance.CurrencyCode, alliance.SecondaryCurrencyCode, alliance.ExchangeRate, tourCurrency)
        ?? throw new BusinessRuleException("currency_not_allowed", alliance.CurrencyMode == Codes.CurrencyMode.Fixed
            ? $"This alliance works only in {alliance.CurrencyCode} and this tour is priced in {tourCurrency}."
            : $"This alliance works in {alliance.CurrencyCode} and {alliance.SecondaryCurrencyCode}; this tour is priced in {tourCurrency}.");

    private static CancellationPolicy PolicyOf(Tour tour, IEnumerable<TourCancellationRule>? rules = null) =>
        new(tour.NoShowPenaltyPercent, (rules ?? tour.CancellationRules)
            .OrderByDescending(r => r.MinHoursBefore)
            .Select(r => new CancellationRuleSnapshot(r.MinHoursBefore, r.PenaltyPercent)).ToList());

    private static string? NormalizeMode(string? mode)
    {
        if (string.IsNullOrWhiteSpace(mode)) return null;
        var m = mode.Trim().ToUpperInvariant();
        return Codes.PaymentMode.All.Contains(m) ? m
            : throw new ValidationException(new Dictionary<string, string[]> { ["paymentMode"] = ["Use FULL_AT_TOUR, COMMISSION_PREPAID or CREDIT."] });
    }

    /// <summary>
    /// Cobrar la comisión aparte o vender a crédito solo tiene sentido si la comisión está en la misma moneda que el tour.
    /// El crédito además lo debe permitir la alianza, en su moneda, y sin pasar el límite.
    /// </summary>
    /// <param name="rate">Tipo de cambio a la moneda de la alianza; null si la reserva no se liquida en ella (reservas viejas).</param>
    private static IReadOnlyList<string> AllowedModes(Alliance alliance, string tourCurrency, string commissionCurrency, decimal? rate)
    {
        var modes = new List<string> { Codes.PaymentMode.FullAtTour };
        if (tourCurrency != commissionCurrency) return modes;
        modes.Add(Codes.PaymentMode.CommissionPrepaid);
        if (alliance.CreditEnabled && rate is not null) modes.Add(Codes.PaymentMode.Credit);
        return modes;
    }

    private async Task EnsurePaymentModeAsync(string mode, Alliance alliance, string tourCurrency, string commissionCurrency, decimal? rate,
        decimal total, decimal commission, Guid? reservationId, CancellationToken ct)
    {
        if (!AllowedModes(alliance, tourCurrency, commissionCurrency, rate).Contains(mode))
            throw new BusinessRuleException("payment_mode_not_allowed", mode == Codes.PaymentMode.Credit
                ? "This alliance doesn't allow credit for this reservation."
                : "The commission is in another currency, so the client must pay the full amount at the tour.");
        if (mode != Codes.PaymentMode.Credit || alliance.CreditLimit is not { } limit) return;
        var used = await Ledger.CreditUsedAsync(db, alliance.AllianceId, alliance.CurrencyCode, reservationId, ct);
        var needed = Math.Round(PaymentRules.CreditExposure(total, commission) * (rate ?? 1m), 2, MidpointRounding.AwayFromZero);
        if (used + needed > limit)
            throw new BusinessRuleException("credit_limit_exceeded",
                $"Credit limit exceeded: {used:0.00} of {limit:0.00} {alliance.CurrencyCode} is used and this reservation needs {needed:0.00}.");
    }

    /// <summary>En una reserva directa el cliente le paga todo a la operadora: no hay quien cobre la comisión ni a quien darle crédito.</summary>
    private static void EnsureDirectMode(string mode)
    {
        if (mode != Codes.PaymentMode.FullAtTour)
            throw new BusinessRuleException("payment_mode_not_allowed", "In a direct reservation the client pays the full amount to the operator.");
    }

    private sealed record BookableSchedule(TourSchedule Schedule, Guid OperatorCompanyId, string TimeZoneId, string? OperatorEmail);

    /// <summary>Tour y horario activos, día de operación sin excepción, y todavía no empezó.</summary>
    private async Task<BookableSchedule> LoadBookableScheduleAsync(Guid scheduleId, DateOnly date, CancellationToken ct)
    {
        var schedule = await db.TourSchedules
            .Include(s => s.ScheduleStatus).Include(s => s.OperationCalendar)
            .Include(s => s.Tour!).ThenInclude(t => t.TourStatus)
            .FirstOrDefaultAsync(s => s.TourScheduleId == scheduleId, ct) ?? throw new NotFoundException("Schedule");
        var tour = schedule.Tour!;
        var operatorCompany = await db.Companies.IgnoreQueryFilters([QueryFilters.Tenant])
            .Where(c => c.CompanyId == tour.OperatorCompanyId).Select(c => new { c.TimeZoneId, c.Email }).FirstAsync(ct);

        if (tour.TourStatus!.Code != Codes.Status.Active)
            throw new BusinessRuleException("tour_not_active", "This tour is not available for booking.");
        if (schedule.ScheduleStatus!.Code != Codes.Status.Active)
            throw new BusinessRuleException("schedule_not_active", "This schedule is blocked or inactive.");

        var exceptionDates = schedule.OperationCalendar is null ? [] : await db.OperationCalendarExceptions
            .IgnoreQueryFilters([QueryFilters.Tenant])
            .Where(e => e.OperationCalendarId == schedule.OperationCalendar.OperationCalendarId && e.Date == date)
            .Select(e => e.Date).ToListAsync(ct);
        if (!OperationRules.IsOperatingOn(schedule.OperationCalendar, exceptionDates, date))
            throw new BusinessRuleException("not_operating", "The tour doesn't run on that date.");
        if (OperationRules.StartUtc(date, schedule.StartTime, operatorCompany.TimeZoneId) <= clock.UtcNow)
            throw new BusinessRuleException("in_the_past", "That date and time already passed.");

        return new BookableSchedule(schedule, tour.OperatorCompanyId, operatorCompany.TimeZoneId, operatorCompany.Email);
    }

    /// <summary>Spec 2.13: alianza activa y vigente en la fecha del tour.</summary>
    private async Task<Alliance> FindAllianceAsync(Guid operatorId, Guid reservantId, DateOnly date, CancellationToken ct) =>
        await db.Alliances.IgnoreQueryFilters([QueryFilters.Tenant])
            .Where(a => a.OperatorCompanyId == operatorId && a.ReservantCompanyId == reservantId
                && a.AllianceStatus!.Code == Codes.Status.Active && a.StartDate <= date && date <= a.EndDate)
            .OrderByDescending(a => a.StartDate)
            .FirstOrDefaultAsync(ct)
        ?? throw new BusinessRuleException("no_active_alliance", "Your company has no active alliance with this operator for that date.");

    /// <summary>
    /// Spec 2.6: la empresa de la sucursal debe ser la reservante de la alianza. Se usa la sucursal del usuario
    /// salvo que indique otra de su misma empresa. La operadora del tour puede usar una sucursal propia (reserva directa) o
    /// la de una reservante; que haya alianza vigente con ella lo valida FindAllianceAsync.
    /// </summary>
    private async Task<Branch> ResolveBranchAsync(Guid? requested, Guid tourOperatorId, CancellationToken ct)
    {
        var branchId = requested ?? user.BranchId
            ?? throw new ValidationException(new Dictionary<string, string[]> { ["branchId"] = ["Pick the branch this reservation is made from."] });
        var branch = await db.Branches.IgnoreQueryFilters([QueryFilters.Tenant]).Include(b => b.BranchStatus)
            .Include(b => b.Company!).ThenInclude(c => c.CompanyType)
            .Include(b => b.Company!).ThenInclude(c => c.CompanyStatus)
            .FirstOrDefaultAsync(b => b.BranchId == branchId, ct)
            ?? throw new ValidationException(new Dictionary<string, string[]> { ["branchId"] = ["Branch not found."] });

        if (user.CompanyId != tourOperatorId)
            user.EnsureCompany(branch.CompanyId);
        if (branch.Company!.CompanyType!.Code != Codes.CompanyType.Reservant && branch.CompanyId != tourOperatorId)
            throw new BusinessRuleException("not_a_reservant", "Only reservant companies, or the operator of the tour, can create reservations.");
        if (branch.Company.CompanyStatus!.Code != Codes.Status.Active || branch.BranchStatus!.Code != Codes.Status.Active)
            throw new BusinessRuleException("inactive_company", "This company or branch is not active.");
        return branch;
    }

    /// <summary>La sucursal es de la operadora del tour (ResolveBranchAsync ya validó que no sea de otra).</summary>
    private static bool IsDirect(Branch branch) => branch.Company!.CompanyType!.Code == Codes.CompanyType.Operator;

    private async Task EnsureSeatsAsync(TourSchedule schedule, DateOnly date, int seats, Guid? excludeReservationId, CancellationToken ct)
    {
        var held = await SeatCounter.HeldAsync(db, schedule.TourScheduleId, date, excludeReservationId, ct);
        var available = schedule.Capacity - held;
        if (seats > available)
            throw new ConflictException("no_availability", available <= 0
                ? "This schedule is full on that date."
                : $"Only {available} seats are left on that date.");
    }

    private async Task<Reservation> LoadAsync(Guid id, CancellationToken ct) =>
        await db.Reservations
            .Include(r => r.ReservationStatus)
            .Include(r => r.TourSchedule!).ThenInclude(s => s.Tour!).ThenInclude(t => t.OperatorCompany)
            .Include(r => r.Participants)
            .Include(r => r.Branch!).ThenInclude(b => b.Company!).ThenInclude(c => c.CompanyType)
            .Include(r => r.Alliance!).ThenInclude(a => a.ReservantCompany)
            .FirstOrDefaultAsync(r => r.ReservationId == id, ct) ?? throw new NotFoundException("Reservation");

    private static Guid OperatorId(Reservation r) => r.TourSchedule!.Tour!.OperatorCompanyId;

    /// <summary>La empresa que hizo la reserva: la reservante, o la operadora si es directa.</summary>
    private static Guid BookingCompanyId(Reservation r) => r.Alliance?.ReservantCompanyId ?? OperatorId(r);

    /// <summary>Las 48 horas (spec 2.8) protegen a la operadora de cambios de otra empresa; en una directa no aplican.</summary>
    private bool WindowOpen(Reservation r, DateTime startUtc) =>
        r.AllianceId is null ? startUtc > clock.UtcNow : OperationRules.CanModify(startUtc, clock.UtcNow);

    private void EnsureOperatorSide(Reservation r)
    {
        if (!user.IsSuperAdmin && user.CompanyId != OperatorId(r))
            throw new ForbiddenException("Only the tour operator can do this.");
    }

    private void EnsureBookingSide(Reservation r)
    {
        if (!user.IsSuperAdmin && user.CompanyId != BookingCompanyId(r))
            throw new ForbiddenException("Only the company that made the reservation can do this.");
    }

    private Task EnsureStarted(Reservation r)
    {
        if (OperationRules.StartUtc(r.TourDate, r.TourSchedule!.StartTime, r.TimeZoneId) > clock.UtcNow)
            throw new BusinessRuleException("not_started", "The tour hasn't started yet.");
        return Task.CompletedTask;
    }

    /// <summary>Avisa a todos los correos escritos en los participantes de la reserva.</summary>
    private Task NotifyCustomerAsync(Reservation r, string eventType, CancellationToken ct) =>
        notifications.QueueAsync(r.ReservationId, eventType, r.Participants.Select(p => p.Email), ct);

    /// <summary>Sin alianza (reserva directa de la operadora) no hay reservante a quién avisar.</summary>
    private static string? ReservantEmail(Reservation r) =>
        r.Alliance is null ? null : r.Branch?.Email ?? r.Alliance.ReservantCompany?.Email;

    private static void RequireReason(ReasonRequest req) => new Validator()
        .Required(req.Reason, "reason", 500)
        .ThrowIfInvalid();

    private static void ValidateParticipants(IReadOnlyList<ParticipantRequest>? participants)
    {
        var v = new Validator()
            .Check(participants is { Count: > 0 }, "participants", "Add at least one participant.")
            .Check(participants is null || participants.Count <= MaxParticipants, "participants", $"At most {MaxParticipants} per reservation.");
        for (var i = 0; participants is not null && i < participants.Count; i++)
        {
            var p = participants[i];
            v.Required(p.FirstName, $"participants[{i}].firstName", 100)
             .Required(p.LastName, $"participants[{i}].lastName", 100)
             .Email(p.Email, $"participants[{i}].email")
             .MaxLength(p.Phone, $"participants[{i}].phone", 50)
             .MaxLength(p.Notes, $"participants[{i}].notes", 1000);
        }
        v.ThrowIfInvalid();
    }

    private void AddParticipants(Guid reservationId, IEnumerable<ParticipantRequest> participants)
    {
        foreach (var p in participants)
            db.Participants.Add(new Participant
            {
                ParticipantId = Guid.CreateVersion7(),
                ReservationId = reservationId,
                FirstName = p.FirstName.Trim(),
                LastName = p.LastName.Trim(),
                Email = p.Email?.Trim(),
                Phone = p.Phone?.Trim(),
                Notes = p.Notes?.Trim(),
            });
    }

    private async Task AddHistoryAsync(Guid reservationId, string? from, string to, string? notes, CancellationToken ct) =>
        db.ReservationStatusHistories.Add(new ReservationStatusHistory
        {
            ReservationStatusHistoryId = Guid.CreateVersion7(),
            ReservationId = reservationId,
            PreviousStatusId = from is null ? null : await catalogs.IdAsync<ReservationStatus>(from, ct),
            NewStatusId = await catalogs.IdAsync<ReservationStatus>(to, ct),
            ChangedBy = user.UserId ?? Guid.Empty,
            ChangedAt = clock.UtcNow,
            Notes = notes?.Trim(),
        });

    private static string Time(TimeOnly t) => t.ToString("HH:mm", CultureInfo.InvariantCulture);
}
