using System.Globalization;
using GestorReservas.Application.Abstractions;
using GestorReservas.Application.Common;
using GestorReservas.Application.Tours;
using GestorReservas.Domain.Common;
using GestorReservas.Domain.Entities;
using GestorReservas.Domain.Rules;
using Microsoft.EntityFrameworkCore;
using static GestorReservas.Domain.Common.Codes.Reservation;

namespace GestorReservas.Application.Reservations;

/// <summary>Reservas y participantes (spec 2.5 a 2.10, 4.10, 4.11, 6.1).</summary>
public sealed class ReservationService(
    IAppDbContext db, IUnitOfWork uow, ICurrentUser user, Catalogs catalogs, NotificationQueue notifications, IClock clock)
{
    public const int MaxParticipants = 100;

    // ---------- Consultas ----------

    /// <summary>Las dos empresas de la alianza ven la reserva: la reservante que la hizo y la operadora del tour.</summary>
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
                OperatorName = r.Alliance!.OperatorCompany!.CommercialName, ReservantName = r.Alliance.ReservantCompany!.CommercialName,
                BranchName = r.Branch!.Name, r.NumberOfParticipants, r.PriceSnapshot, r.CurrencyCode, r.CreatedAt,
            }).ToListAsync(ct);

        var items = rows.Select(r => new ReservationSummary(r.ReservationId, r.Status, r.TourDate, Time(r.StartTime), r.TourId, r.TourName,
            r.OperatorName, r.ReservantName, r.BranchName, r.NumberOfParticipants, r.PriceSnapshot * r.NumberOfParticipants,
            r.CurrencyCode, r.CreatedAt)).ToList();
        return new(items, total, page.SafePage, page.SafeSize);
    }

    public async Task<ReservationDto> GetAsync(Guid id, CancellationToken ct)
    {
        var r = await db.Reservations
            .Include(x => x.ReservationStatus)
            .Include(x => x.Alliance!).ThenInclude(a => a.OperatorCompany)
            .Include(x => x.Alliance!).ThenInclude(a => a.ReservantCompany)
            .Include(x => x.Branch)
            .Include(x => x.TourSchedule!).ThenInclude(s => s.Tour)
            .Include(x => x.Participants)
            .FirstOrDefaultAsync(x => x.ReservationId == id, ct) ?? throw new NotFoundException("Reservation");

        var statusCodes = await db.ReservationStatuses.ToDictionaryAsync(s => s.Id, s => s.Code, ct);
        var history = await db.ReservationStatusHistories.Where(h => h.ReservationId == id).OrderBy(h => h.ChangedAt).ToListAsync(ct);

        var start = OperationRules.StartUtc(r.TourDate, r.TourSchedule!.StartTime, r.TimeZoneId);
        var status = r.ReservationStatus!.Code;
        return new ReservationDto(
            r.ReservationId, status, r.AllianceId,
            r.TourSchedule.TourId, r.TourSchedule.Tour!.Name, r.TourScheduleId, r.TourDate, Time(r.TourSchedule.StartTime), r.TimeZoneId,
            r.Alliance!.OperatorCompanyId, r.Alliance.OperatorCompany!.CommercialName,
            r.Alliance.ReservantCompanyId, r.Alliance.ReservantCompany!.CommercialName, r.BranchId, r.Branch!.Name,
            r.NumberOfParticipants, r.PriceSnapshot, r.PriceSnapshot * r.NumberOfParticipants, r.CurrencyCode,
            r.CommissionTypeSnapshot, r.CommissionValueSnapshot, r.CommissionAmountSnapshot, r.CommissionCurrencyCode,
            r.ConfirmationDate, r.CancellationDate, r.CancellationReason, r.CreatedAt,
            ReservationStatusMachine.Editable.Contains(status) && OperationRules.CanModify(start, clock.UtcNow),
            r.Participants.OrderBy(p => p.LastName).ThenBy(p => p.FirstName)
                .Select(p => new ParticipantDto(p.ParticipantId, p.FirstName, p.LastName, p.Email, p.Phone, p.Notes)).ToList(),
            history.Select(h => new StatusHistoryDto(
                h.PreviousStatusId is { } prev ? statusCodes.GetValueOrDefault(prev) : null,
                statusCodes.GetValueOrDefault(h.NewStatusId, "?"), h.ChangedAt, h.ChangedBy, h.Notes)).ToList());
    }

    // ---------- Crear ----------

    public async Task<ReservationDto> CreateAsync(CreateReservationRequest req, CancellationToken ct)
    {
        ValidateParticipants(req.Participants);

        var branch = await ResolveBranchAsync(req.BranchId, ct);
        var target = await LoadBookableScheduleAsync(req.TourScheduleId, req.TourDate, ct);
        var alliance = await FindAllianceAsync(target.OperatorCompanyId, branch.CompanyId, req.TourDate, ct);
        var count = req.Participants.Count;

        var id = await uow.InTransactionAsync(async tct =>
        {
            await uow.LockScheduleAsync(target.Schedule.TourScheduleId, tct);
            await EnsureSeatsAsync(target.Schedule, req.TourDate, count, null, tct);

            var reservation = new Reservation
            {
                ReservationId = Guid.CreateVersion7(),
                AllianceId = alliance.AllianceId,
                BranchId = branch.BranchId,
                TourScheduleId = target.Schedule.TourScheduleId,
                TourDate = req.TourDate,
                TimeZoneId = target.TimeZoneId,
                ReservationStatusId = await catalogs.IdAsync<ReservationStatus>(Requested, tct),
                NumberOfParticipants = count,
                // Spec 2.10: precio y comisión se copian al reservar y no cambian después.
                PriceSnapshot = target.Schedule.CurrentPrice,
                CurrencyCode = target.Schedule.CurrencyCode,
                CommissionTypeSnapshot = alliance.CommissionType,
                CommissionValueSnapshot = alliance.CommissionValue,
                CommissionAmountSnapshot = OperationRules.Commission(alliance.CommissionType, alliance.CommissionValue, target.Schedule.CurrentPrice, count),
                CommissionCurrencyCode = alliance.CommissionType == "PERCENTAGE" ? target.Schedule.CurrencyCode : alliance.CurrencyCode,
            };
            db.Reservations.Add(reservation);
            AddParticipants(reservation.ReservationId, req.Participants);
            await AddHistoryAsync(reservation.ReservationId, null, Requested, null, tct);
            await notifications.QueueAsync(reservation.ReservationId, NotificationEvents.Created, target.OperatorEmail, tct);
            await db.SaveChangesAsync(tct);
            return reservation.ReservationId;
        }, ct);

        return await GetAsync(id, ct);
    }

    // ---------- Modificar ----------

    /// <summary>
    /// Spec 2.8: solo con más de 48 horas antes del inicio. Si una reserva confirmada cambia de fecha, horario o cantidad,
    /// vuelve a Solicitada para que la operadora la confirme otra vez. El precio y la comisión por persona no cambian.
    /// </summary>
    public async Task<ReservationDto> UpdateAsync(Guid id, UpdateReservationRequest req, CancellationToken ct)
    {
        ValidateParticipants(req.Participants);
        var reservation = await LoadAsync(id, ct);
        EnsureReservantSide(reservation);
        var status = reservation.ReservationStatus!.Code;
        if (!ReservationStatusMachine.Editable.Contains(status))
            throw new BusinessRuleException("not_editable", $"A reservation in status {status} can't be changed.");
        var currentStart = OperationRules.StartUtc(reservation.TourDate, reservation.TourSchedule!.StartTime, reservation.TimeZoneId);
        if (!OperationRules.CanModify(currentStart, clock.UtcNow))
            throw new BusinessRuleException("modification_window_closed", "Reservations can only be changed more than 48 hours before the tour starts.");

        var target = await LoadBookableScheduleAsync(req.TourScheduleId, req.TourDate, ct);
        if (target.Schedule.TourId != reservation.TourSchedule.TourId)
            throw new BusinessRuleException("different_tour", "A reservation can only move to another schedule of the same tour. Create a new reservation instead.");
        if (req.TourDate != reservation.TourDate)
            await FindAllianceAsync(target.OperatorCompanyId, reservation.Alliance!.ReservantCompanyId, req.TourDate, ct);

        var count = req.Participants.Count;
        var bookingChanged = req.TourDate != reservation.TourDate || req.TourScheduleId != reservation.TourScheduleId
            || count != reservation.NumberOfParticipants;

        await uow.InTransactionAsync(async tct =>
        {
            await uow.LockScheduleAsync(target.Schedule.TourScheduleId, tct);
            await EnsureSeatsAsync(target.Schedule, req.TourDate, count, reservation.ReservationId, tct);

            reservation.TourScheduleId = req.TourScheduleId;
            reservation.TourDate = req.TourDate;
            reservation.NumberOfParticipants = count;
            reservation.CommissionAmountSnapshot = OperationRules.Commission(
                reservation.CommissionTypeSnapshot, reservation.CommissionValueSnapshot, reservation.PriceSnapshot, count);

            foreach (var p in reservation.Participants) db.Participants.Remove(p);
            AddParticipants(reservation.ReservationId, req.Participants);

            if (status == Confirmed && bookingChanged)
            {
                reservation.ReservationStatusId = await catalogs.IdAsync<ReservationStatus>(Requested, tct);
                reservation.ConfirmationDate = null;
                await AddHistoryAsync(reservation.ReservationId, Confirmed, Requested, "Changed by the reservant; needs confirmation again.", tct);
            }
            await notifications.QueueAsync(reservation.ReservationId, NotificationEvents.Modified, target.OperatorEmail, tct);
            await db.SaveChangesAsync(tct);
            return true;
        }, ct);

        return await GetAsync(id, ct);
    }

    // ---------- Cambios de estado (spec 6.1) ----------

    public Task<ReservationDto> ConfirmAsync(Guid id, CancellationToken ct) =>
        TransitionAsync(id, Confirmed, operatorSide: true, null, async r =>
        {
            r.ConfirmationDate = clock.UtcNow;
            await notifications.QueueAsync(r.ReservationId, NotificationEvents.Confirmed, ReservantEmail(r), ct);
        }, ct);

    public Task<ReservationDto> RejectAsync(Guid id, ReasonRequest req, CancellationToken ct)
    {
        RequireReason(req);
        return TransitionAsync(id, Rejected, operatorSide: true, req.Reason, r =>
            notifications.QueueAsync(r.ReservationId, NotificationEvents.Rejected, ReservantEmail(r), ct), ct);
    }

    /// <summary>La reservante cancela antes del inicio. El cupo se libera de inmediato (spec 2.9).</summary>
    public Task<ReservationDto> CancelAsync(Guid id, ReasonRequest req, CancellationToken ct)
    {
        RequireReason(req);
        return TransitionAsync(id, Cancelled, operatorSide: false, req.Reason, async r =>
        {
            if (OperationRules.StartUtc(r.TourDate, r.TourSchedule!.StartTime, r.TimeZoneId) <= clock.UtcNow)
                throw new BusinessRuleException("already_started", "The tour already started. The operator marks it as completed or no-show.");
            r.CancellationDate = clock.UtcNow;
            r.CancellationReason = req.Reason!.Trim();
            await notifications.QueueAsync(r.ReservationId, NotificationEvents.Cancelled, r.Alliance!.OperatorCompany!.Email, ct);
        }, ct);
    }

    public Task<ReservationDto> CompleteAsync(Guid id, CancellationToken ct) =>
        TransitionAsync(id, Completed, operatorSide: true, null, r => EnsureStarted(r), ct);

    public Task<ReservationDto> NoShowAsync(Guid id, ReasonRequest req, CancellationToken ct) =>
        TransitionAsync(id, NoShow, operatorSide: true, req.Reason, r => EnsureStarted(r), ct);

    private async Task<ReservationDto> TransitionAsync(
        Guid id, string to, bool operatorSide, string? notes, Func<Reservation, Task> apply, CancellationToken ct)
    {
        var reservation = await LoadAsync(id, ct);
        if (operatorSide) EnsureOperatorSide(reservation); else EnsureReservantSide(reservation);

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
    /// salvo que indique otra de su misma empresa.
    /// </summary>
    private async Task<Branch> ResolveBranchAsync(Guid? requested, CancellationToken ct)
    {
        var branchId = requested ?? user.BranchId
            ?? throw new ValidationException(new Dictionary<string, string[]> { ["branchId"] = ["Pick the branch this reservation is made from."] });
        var branch = await db.Branches.IgnoreQueryFilters([QueryFilters.Tenant]).Include(b => b.BranchStatus)
            .Include(b => b.Company!).ThenInclude(c => c.CompanyType)
            .Include(b => b.Company!).ThenInclude(c => c.CompanyStatus)
            .FirstOrDefaultAsync(b => b.BranchId == branchId, ct)
            ?? throw new ValidationException(new Dictionary<string, string[]> { ["branchId"] = ["Branch not found."] });

        user.EnsureCompany(branch.CompanyId);
        if (branch.Company!.CompanyType!.Code != Codes.CompanyType.Reservant)
            throw new BusinessRuleException("not_a_reservant", "Only reservant companies can create reservations.");
        if (branch.Company.CompanyStatus!.Code != Codes.Status.Active || branch.BranchStatus!.Code != Codes.Status.Active)
            throw new BusinessRuleException("inactive_company", "This company or branch is not active.");
        return branch;
    }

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
            .Include(r => r.TourSchedule)
            .Include(r => r.Participants)
            .Include(r => r.Branch)
            .Include(r => r.Alliance!).ThenInclude(a => a.OperatorCompany)
            .Include(r => r.Alliance!).ThenInclude(a => a.ReservantCompany)
            .FirstOrDefaultAsync(r => r.ReservationId == id, ct) ?? throw new NotFoundException("Reservation");

    private void EnsureOperatorSide(Reservation r)
    {
        if (!user.IsSuperAdmin && user.CompanyId != r.Alliance!.OperatorCompanyId)
            throw new ForbiddenException("Only the tour operator can do this.");
    }

    private void EnsureReservantSide(Reservation r)
    {
        if (!user.IsSuperAdmin && user.CompanyId != r.Alliance!.ReservantCompanyId)
            throw new ForbiddenException("Only the reservant company can do this.");
    }

    private Task EnsureStarted(Reservation r)
    {
        if (OperationRules.StartUtc(r.TourDate, r.TourSchedule!.StartTime, r.TimeZoneId) > clock.UtcNow)
            throw new BusinessRuleException("not_started", "The tour hasn't started yet.");
        return Task.CompletedTask;
    }

    private static string? ReservantEmail(Reservation r) => r.Branch?.Email ?? r.Alliance?.ReservantCompany?.Email;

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
