using System.Globalization;
using GestorReservas.Application.Abstractions;
using GestorReservas.Application.Common;
using GestorReservas.Domain.Common;
using GestorReservas.Domain.Entities;
using GestorReservas.Domain.Rules;
using Microsoft.EntityFrameworkCore;

namespace GestorReservas.Application.Tours;

/// <summary>Tours, horarios, calendario de operación, excepciones, historial de precios y disponibilidad (spec 2.4, 2.5, 4.6 a 4.9).</summary>
public sealed class TourService(IAppDbContext db, ICurrentUser user, Catalogs catalogs, IClock clock)
{
    private static readonly string[] TourStatuses = [Codes.Status.Active, Codes.Status.Inactive, Codes.Status.Blocked];
    private static readonly string[] ScheduleStatuses = [Codes.Status.Active, Codes.Status.Blocked, Codes.Status.Inactive];
    private static readonly string[] ExceptionTypes = ["BLOCKED", "HOLIDAY", "SUSPENDED"];
    public const int MaxAvailabilityDays = 62;

    // ---------- Tours ----------

    /// <summary>La operadora ve todos sus tours. Una reservante ve solo los tours activos de sus operadoras aliadas.</summary>
    public async Task<PagedResult<TourSummary>> ListAsync(string? search, Guid? operatorCompanyId, PageQuery page, CancellationToken ct)
    {
        var q = db.Tours.AsQueryable();
        if (!user.IsSuperAdmin)
        {
            var own = user.CompanyId;
            q = q.Where(t => t.OperatorCompanyId == own || t.TourStatus!.Code == Codes.Status.Active);
        }
        if (operatorCompanyId is { } op) q = q.Where(t => t.OperatorCompanyId == op);
        if (!string.IsNullOrWhiteSpace(search)) q = q.Where(t => t.Name.Contains(search) || t.Code.Contains(search));

        var total = await q.CountAsync(ct);
        var items = await q.OrderBy(t => t.Name)
            .Select(t => new TourSummary(t.TourId, t.OperatorCompanyId, t.OperatorCompany!.CommercialName, t.Code, t.Name, t.DurationMinutes, t.TourStatus!.Code))
            .Skip(page.Skip).Take(page.SafeSize).ToListAsync(ct);
        return new(items, total, page.SafePage, page.SafeSize);
    }

    public async Task<TourDto> GetAsync(Guid id, CancellationToken ct)
    {
        var tour = await db.Tours
            .Include(t => t.OperatorCompany).Include(t => t.TourStatus)
            .Include(t => t.Schedules).ThenInclude(s => s.ScheduleStatus)
            .Include(t => t.Schedules).ThenInclude(s => s.OperationCalendar)
            .Include(t => t.Inclusions).ThenInclude(i => i.InclusionItem)
            .Include(t => t.CancellationRules)
            .FirstOrDefaultAsync(t => t.TourId == id, ct) ?? throw new NotFoundException("Tour");

        var isOwner = user.IsSuperAdmin || user.CompanyId == tour.OperatorCompanyId;
        if (!isOwner && tour.TourStatus!.Code != Codes.Status.Active)
            throw new NotFoundException("Tour");

        var schedules = tour.Schedules
            .Where(s => isOwner || s.ScheduleStatus!.Code == Codes.Status.Active)
            .OrderBy(s => s.StartTime)
            .Select(ToDto).ToList();
        return new TourDto(tour.TourId, tour.OperatorCompanyId, tour.OperatorCompany!.CommercialName, tour.OperatorCompany.TimeZoneId,
            tour.Code, tour.Name, tour.Description, tour.DurationMinutes, tour.Restrictions, tour.Recommendations,
            tour.TourStatus!.Code, schedules, tour.OffersPickup, tour.OperatorCompany.Address,
            tour.Inclusions.Where(i => i.InclusionItem is not null).OrderBy(i => i.InclusionItem!.Name)
                .Select(i => new TourInclusionDto(i.InclusionItemId, i.InclusionItem!.Name, i.Details)).ToList(),

            PolicyOf(tour));
    }

    public static CancellationPolicyDto PolicyOf(Tour tour) => new(tour.NoShowPenaltyPercent,
        tour.CancellationRules.OrderByDescending(r => r.MinHoursBefore)
            .Select(r => new CancellationRuleDto(r.MinHoursBefore, r.PenaltyPercent)).ToList());

    /// <summary>Reemplaza la política de cancelación. Las reservas ya hechas conservan la política con la que se reservaron.</summary>
    public async Task<TourDto> SetCancellationPolicyAsync(Guid id, CancellationPolicyDto r, CancellationToken ct)
    {
        var rules = r.Rules ?? [];
        var v = new Validator()
            .Check(r.NoShowPenaltyPercent is >= 0 and <= 100, "noShowPenaltyPercent", "Use a percentage from 0 to 100.")
            .Check(rules.Count <= 10, "rules", "At most 10 rules.")
            .Check(rules.Select(x => x.MinHoursBefore).Distinct().Count() == rules.Count, "rules", "Each rule needs a different number of hours.");
        for (var i = 0; i < rules.Count; i++)
            v.Check(rules[i].MinHoursBefore is >= 0 and <= 8760, $"rules[{i}].minHoursBefore", "Use 0 to 8760 hours.")
             .Check(rules[i].PenaltyPercent is >= 0 and <= 100, $"rules[{i}].penaltyPercent", "Use a percentage from 0 to 100.");
        v.ThrowIfInvalid();

        var tour = await LoadOwnTourAsync(id, ct);
        tour.NoShowPenaltyPercent = r.NoShowPenaltyPercent;
        // Las reglas con las mismas horas se actualizan en su lugar, así no choca el índice único (TourId, MinHoursBefore).
        var existing = await db.TourCancellationRules.Where(x => x.TourId == id).ToListAsync(ct);
        foreach (var old in existing.Where(o => rules.All(n => n.MinHoursBefore != o.MinHoursBefore)))
            db.TourCancellationRules.Remove(old);
        foreach (var rule in rules)
        {
            var current = existing.FirstOrDefault(o => o.MinHoursBefore == rule.MinHoursBefore);
            if (current is not null)
                current.PenaltyPercent = rule.PenaltyPercent;
            else
                db.TourCancellationRules.Add(new TourCancellationRule
                {
                    TourCancellationRuleId = Guid.CreateVersion7(),
                    TourId = id,
                    MinHoursBefore = rule.MinHoursBefore,
                    PenaltyPercent = rule.PenaltyPercent,
                });
        }
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<TourDto> CreateAsync(TourRequest r, CancellationToken ct)
    {
        Validate(r);
        var operatorId = user.ActingCompany(r.OperatorCompanyId, "operatorCompanyId");
        var type = await db.Companies.IgnoreQueryFilters([QueryFilters.Tenant])
            .Where(c => c.CompanyId == operatorId).Select(c => c.CompanyType!.Code).FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException("Company");
        if (type != Codes.CompanyType.Operator)
            throw new BusinessRuleException("not_an_operator", "Only tour operator companies can create tours.");
        await EnsureUniqueCodeAsync(operatorId, r.Code.Trim(), null, ct);

        var tour = new Tour
        {
            TourId = Guid.CreateVersion7(),
            OperatorCompanyId = operatorId,
            // Un tour nuevo nace inactivo; se publica cuando tiene horarios.
            TourStatusId = await catalogs.IdAsync<TourStatus>(Codes.Status.Inactive, ct),
        };
        Apply(tour, r);
        if (r.Inclusions is not null)
            await ApplyInclusionsAsync(tour, r.Inclusions, ct);
        db.Tours.Add(tour);
        await db.SaveChangesAsync(ct);
        return await GetAsync(tour.TourId, ct);
    }

    public async Task<TourDto> UpdateAsync(Guid id, TourRequest r, CancellationToken ct)
    {
        Validate(r);
        var tour = await LoadOwnTourAsync(id, ct);
        await EnsureUniqueCodeAsync(tour.OperatorCompanyId, r.Code.Trim(), id, ct);
        Apply(tour, r);
        if (r.Inclusions is not null)
        {
            await db.TourInclusions.Where(i => i.TourId == id).LoadAsync(ct);
            await ApplyInclusionsAsync(tour, r.Inclusions, ct);
        }
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    /// <summary>ACTIVE publica (tour.publish), INACTIVE archiva (tour.archive), BLOCKED bloquea (tour.update).</summary>
    public async Task<TourDto> SetStatusAsync(Guid id, StatusRequest r, CancellationToken ct)
    {
        var tour = await LoadOwnTourAsync(id, ct);
        var code = r.Status?.Trim().ToUpperInvariant() ?? "";
        user.Require(code switch
        {
            Codes.Status.Active => Permissions.TourPublish,
            Codes.Status.Inactive => Permissions.TourArchive,
            _ => Permissions.TourUpdate,
        });
        tour.TourStatusId = await catalogs.RequireCodeAsync<TourStatus>(code, "status", TourStatuses, ct);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var tour = await LoadOwnTourAsync(id, ct);
        var scheduleIds = await db.TourSchedules.Where(s => s.TourId == id).Select(s => s.TourScheduleId).ToListAsync(ct);
        await EnsureNoUpcomingReservationsAsync(scheduleIds, ct);
        db.Tours.Remove(tour);
        await db.SaveChangesAsync(ct);
    }

    // ---------- Horarios ----------

    public async Task<ScheduleDto> AddScheduleAsync(Guid tourId, ScheduleRequest r, CancellationToken ct)
    {
        var start = ValidateSchedule(r);
        await LoadOwnTourAsync(tourId, ct);
        var schedule = new TourSchedule
        {
            TourScheduleId = Guid.CreateVersion7(),
            TourId = tourId,
            ScheduleStatusId = await catalogs.IdAsync<ScheduleStatus>(Codes.Status.Active, ct),
            StartTime = start,
            Capacity = r.Capacity,
            CurrentPrice = r.Price,
            CurrencyCode = r.CurrencyCode,
        };
        schedule.OperationCalendar = new OperationCalendar { OperationCalendarId = Guid.CreateVersion7(), TourScheduleId = schedule.TourScheduleId };
        ApplyDays(schedule.OperationCalendar, r.Days);
        db.TourSchedules.Add(schedule);
        db.PriceHistories.Add(NewPriceHistory(schedule, null, r.PriceChangeReason ?? "Initial price"));
        await db.SaveChangesAsync(ct);
        return await GetScheduleAsync(schedule.TourScheduleId, ct);
    }

    public async Task<ScheduleDto> GetScheduleAsync(Guid id, CancellationToken ct)
    {
        var s = await db.TourSchedules.Include(x => x.ScheduleStatus).Include(x => x.OperationCalendar)
            .FirstOrDefaultAsync(x => x.TourScheduleId == id, ct) ?? throw new NotFoundException("Schedule");
        return ToDto(s);
    }

    /// <summary>
    /// Cambia hora, cupo, precio y días. Un cambio de precio queda en PriceHistory; las reservas hechas conservan su precio.
    /// El cupo no puede bajar de lo que ya está reservado en una fecha futura.
    /// </summary>
    public async Task<ScheduleDto> UpdateScheduleAsync(Guid id, ScheduleRequest r, CancellationToken ct)
    {
        var start = ValidateSchedule(r);
        var schedule = await LoadOwnScheduleAsync(id, ct);

        if (r.Capacity < schedule.Capacity)
        {
            var today = DateOnly.FromDateTime(clock.UtcNow.AddDays(-1));
            var held = await SeatCounter.HeldAsync(db, [id], today, DateOnly.MaxValue, null, ct);
            var max = held.Count == 0 ? 0 : held.Values.Max();
            if (r.Capacity < max)
                throw new ConflictException("capacity_below_reserved", $"A future date already has {max} seats reserved. Capacity can't go below that.");
        }

        if (r.Price != schedule.CurrentPrice || r.CurrencyCode != schedule.CurrencyCode)
        {
            var previous = schedule.CurrentPrice;
            schedule.CurrentPrice = r.Price;
            schedule.CurrencyCode = r.CurrencyCode;
            db.PriceHistories.Add(NewPriceHistory(schedule, previous, r.PriceChangeReason));
        }
        schedule.StartTime = start;
        schedule.Capacity = r.Capacity;
        ApplyDays(schedule.OperationCalendar!, r.Days);
        await db.SaveChangesAsync(ct);
        return await GetScheduleAsync(id, ct);
    }

    /// <summary>BLOCKED necesita schedule.block, ACTIVE schedule.unblock, INACTIVE schedule.update.</summary>
    public async Task<ScheduleDto> SetScheduleStatusAsync(Guid id, StatusRequest r, CancellationToken ct)
    {
        var schedule = await LoadOwnScheduleAsync(id, ct);
        var code = r.Status?.Trim().ToUpperInvariant() ?? "";
        user.Require(code switch
        {
            Codes.Status.Blocked => Permissions.ScheduleBlock,
            Codes.Status.Active => Permissions.ScheduleUnblock,
            _ => Permissions.ScheduleUpdate,
        });
        schedule.ScheduleStatusId = await catalogs.RequireCodeAsync<ScheduleStatus>(code, "status", ScheduleStatuses, ct);
        await db.SaveChangesAsync(ct);
        return await GetScheduleAsync(id, ct);
    }

    public async Task DeleteScheduleAsync(Guid id, CancellationToken ct)
    {
        var schedule = await LoadOwnScheduleAsync(id, ct);
        await EnsureNoUpcomingReservationsAsync([id], ct);
        if (schedule.OperationCalendar is { } cal) db.OperationCalendars.Remove(cal);
        db.TourSchedules.Remove(schedule);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<PriceHistoryDto>> PriceHistoryAsync(Guid scheduleId, CancellationToken ct)
    {
        await LoadOwnScheduleAsync(scheduleId, ct);
        return await db.PriceHistories.Where(p => p.TourScheduleId == scheduleId)
            .OrderByDescending(p => p.EffectiveFrom)
            .Select(p => new PriceHistoryDto(p.PreviousPrice, p.NewPrice, p.CurrencyCode, p.EffectiveFrom, p.ChangedBy, p.Reason))
            .ToListAsync(ct);
    }

    // ---------- Excepciones del calendario ----------

    public async Task<IReadOnlyList<CalendarExceptionDto>> ListExceptionsAsync(Guid scheduleId, DateOnly? from, CancellationToken ct)
    {
        var schedule = await db.TourSchedules.Include(s => s.OperationCalendar).FirstOrDefaultAsync(s => s.TourScheduleId == scheduleId, ct)
            ?? throw new NotFoundException("Schedule");
        var since = from ?? DateOnly.FromDateTime(clock.UtcNow);
        return await db.OperationCalendarExceptions
            .Where(e => e.OperationCalendarId == schedule.OperationCalendar!.OperationCalendarId && e.Date >= since)
            .OrderBy(e => e.Date)
            .Select(e => new CalendarExceptionDto(e.OperationCalendarExceptionId, e.Date, e.Type, e.Reason))
            .ToListAsync(ct);
    }

    /// <summary>Bloquea una fecha (feriado, suspensión...). Las reservas existentes no se cancelan solas: el operador decide.</summary>
    public async Task<CalendarExceptionDto> AddExceptionAsync(Guid scheduleId, CalendarExceptionRequest r, CancellationToken ct)
    {
        var type = r.Type?.Trim().ToUpperInvariant();
        new Validator()
            .Check(ExceptionTypes.Contains(type), "type", "Use BLOCKED, HOLIDAY or SUSPENDED.")
            .MaxLength(r.Reason, "reason", 500)
            .ThrowIfInvalid();
        var schedule = await LoadOwnScheduleAsync(scheduleId, ct);
        var calendarId = schedule.OperationCalendar!.OperationCalendarId;

        // UX_OCE_Calendar_Date incluye filas eliminadas: si la fecha existió antes, se reactiva.
        var row = await db.OperationCalendarExceptions.IgnoreQueryFilters()
            .FirstOrDefaultAsync(e => e.OperationCalendarId == calendarId && e.Date == r.Date, ct);
        if (row is { DeletedAt: null })
            throw new ConflictException("duplicate_exception", "This date already has an exception.");
        if (row is null)
        {
            row = new OperationCalendarException { OperationCalendarExceptionId = Guid.CreateVersion7(), OperationCalendarId = calendarId, Date = r.Date };
            db.OperationCalendarExceptions.Add(row);
        }
        row.Type = type!;
        row.Reason = r.Reason?.Trim();
        row.DeletedAt = null;
        row.DeletedBy = null;
        await db.SaveChangesAsync(ct);
        return new(row.OperationCalendarExceptionId, row.Date, row.Type, row.Reason);
    }

    public async Task RemoveExceptionAsync(Guid scheduleId, Guid exceptionId, CancellationToken ct)
    {
        var schedule = await LoadOwnScheduleAsync(scheduleId, ct);
        var row = await db.OperationCalendarExceptions.FirstOrDefaultAsync(e =>
            e.OperationCalendarExceptionId == exceptionId && e.OperationCalendarId == schedule.OperationCalendar!.OperationCalendarId, ct)
            ?? throw new NotFoundException("Calendar exception");
        db.OperationCalendarExceptions.Remove(row);
        await db.SaveChangesAsync(ct);
    }

    // ---------- Disponibilidad ----------

    /// <summary>
    /// Cupos libres por horario y fecha (spec 2.5). Se calcula en cada consulta, nunca se guarda.
    /// Para una reservante, también indica si tiene una alianza activa ese día.
    /// </summary>
    public async Task<IReadOnlyList<AvailabilityDto>> AvailabilityAsync(Guid tourId, DateOnly from, DateOnly to, CancellationToken ct)
    {
        if (to < from || to.DayNumber - from.DayNumber >= MaxAvailabilityDays)
            throw new ValidationException(new Dictionary<string, string[]> { ["to"] = [$"Use a range of 1 to {MaxAvailabilityDays} days, with 'to' on or after 'from'."] });

        var tour = await db.Tours.Include(t => t.TourStatus).FirstOrDefaultAsync(t => t.TourId == tourId, ct) ?? throw new NotFoundException("Tour");
        var isOwner = user.IsSuperAdmin || user.CompanyId == tour.OperatorCompanyId;
        if (!isOwner && tour.TourStatus!.Code != Codes.Status.Active)
            throw new NotFoundException("Tour");
        var timeZone = await db.Companies.IgnoreQueryFilters([QueryFilters.Tenant])
            .Where(c => c.CompanyId == tour.OperatorCompanyId).Select(c => c.TimeZoneId).FirstAsync(ct);

        var schedules = await db.TourSchedules.Include(s => s.ScheduleStatus).Include(s => s.OperationCalendar)
            .Where(s => s.TourId == tourId && (isOwner || s.ScheduleStatus!.Code == Codes.Status.Active))
            .OrderBy(s => s.StartTime).ToListAsync(ct);
        var scheduleIds = schedules.Select(s => s.TourScheduleId).ToList();
        var calendarIds = schedules.Where(s => s.OperationCalendar is not null).Select(s => s.OperationCalendar!.OperationCalendarId).ToList();

        var exceptions = await db.OperationCalendarExceptions.IgnoreQueryFilters([QueryFilters.Tenant])
            .Where(e => calendarIds.Contains(e.OperationCalendarId) && e.Date >= from && e.Date <= to)
            .Select(e => new { e.OperationCalendarId, e.Date, e.Type }).ToListAsync(ct);
        var held = await SeatCounter.HeldAsync(db, scheduleIds, from, to, null, ct);

        // Rango de fechas cubierto por una alianza activa con la empresa del usuario (solo aplica a reservantes).
        var alliances = isOwner ? [] : await db.Alliances
            .Where(a => a.OperatorCompanyId == tour.OperatorCompanyId && a.ReservantCompanyId == user.CompanyId
                && a.AllianceStatus!.Code == Codes.Status.Active && a.StartDate <= to && a.EndDate >= from)
            .Select(a => new { a.StartDate, a.EndDate }).ToListAsync(ct);

        var now = clock.UtcNow;
        var result = new List<AvailabilityDto>();
        for (var date = from; date <= to; date = date.AddDays(1))
        {
            foreach (var s in schedules)
            {
                var dayExceptions = exceptions.Where(e => e.OperationCalendarId == s.OperationCalendar?.OperationCalendarId && e.Date == date).ToList();
                if (!OperationRules.IsOperatingOn(s.OperationCalendar, [], date))
                    continue; // el horario no opera ese día de la semana: no se lista
                var seats = held.GetValueOrDefault((s.TourScheduleId, date));
                var available = Math.Max(0, s.Capacity - seats);

                string? reason = null;
                if (dayExceptions.Count > 0) reason = "calendar_" + dayExceptions[0].Type.ToLowerInvariant();
                else if (tour.TourStatus!.Code != Codes.Status.Active) reason = "tour_" + tour.TourStatus.Code.ToLowerInvariant();
                else if (s.ScheduleStatus!.Code != Codes.Status.Active) reason = "schedule_" + s.ScheduleStatus.Code.ToLowerInvariant();
                else if (OperationRules.StartUtc(date, s.StartTime, timeZone) <= now) reason = "past";
                else if (!isOwner && !alliances.Any(a => a.StartDate <= date && date <= a.EndDate)) reason = "no_active_alliance";
                else if (available == 0) reason = "full";

                result.Add(new AvailabilityDto(s.TourScheduleId, date, s.StartTime.ToString("HH:mm", CultureInfo.InvariantCulture),
                    s.Capacity, seats, available, s.CurrentPrice, s.CurrencyCode, reason is null, reason));
            }
        }
        return result;
    }

    // ---------- Ayudantes ----------

    private static ScheduleDto ToDto(TourSchedule s)
    {
        var c = s.OperationCalendar;
        var days = c is null
            ? new ScheduleDays(false, false, false, false, false, false, false)
            : new ScheduleDays(c.Monday, c.Tuesday, c.Wednesday, c.Thursday, c.Friday, c.Saturday, c.Sunday);
        return new ScheduleDto(s.TourScheduleId, s.TourId, s.StartTime.ToString("HH:mm", CultureInfo.InvariantCulture),
            s.Capacity, s.CurrentPrice, s.CurrencyCode, s.ScheduleStatus?.Code ?? "", days);
    }

    private static void Apply(Tour t, TourRequest r)
    {
        t.Code = r.Code.Trim();
        t.Name = r.Name.Trim();
        t.Description = r.Description?.Trim();
        t.DurationMinutes = r.DurationMinutes;
        t.Restrictions = r.Restrictions?.Trim();
        t.Recommendations = r.Recommendations?.Trim();
        if (r.OffersPickup is { } pickup) t.OffersPickup = pickup;
    }

    /// <summary>
    /// Bloque 10: deja el tour con exactamente estas inclusiones, de la lista de su operadora. Solo el administrador
    /// (tour.includes). Actualiza las que siguen, quita las que ya no están y agrega las nuevas.
    /// </summary>
    private async Task ApplyInclusionsAsync(Tour tour, IReadOnlyList<TourInclusionRequest> requested, CancellationToken ct)
    {
        user.Require(Permissions.TourIncludes);
        var ids = requested.Select(i => i.InclusionItemId).ToList();
        var ownItems = await db.InclusionItems.Where(i => i.CompanyId == tour.OperatorCompanyId && ids.Contains(i.InclusionItemId))
            .Select(i => i.InclusionItemId).ToListAsync(ct);
        new Validator()
            .Check(ids.Distinct().Count() == ids.Count, "inclusions", "Each item can be listed only once.")
            .Check(ownItems.Count == ids.Distinct().Count(), "inclusions", "Use items from this company's list.")
            .Check(requested.All(i => i.Details is null || i.Details.Trim().Length <= 200), "inclusions", "Details: at most 200 characters.")
            .ThrowIfInvalid();

        var wanted = requested.ToDictionary(i => i.InclusionItemId, i => string.IsNullOrWhiteSpace(i.Details) ? null : i.Details.Trim());
        foreach (var existing in tour.Inclusions.ToList())
        {
            if (wanted.Remove(existing.InclusionItemId, out var details))
                existing.Details = details;
            else
            {
                tour.Inclusions.Remove(existing);
                db.TourInclusions.Remove(existing);
            }
        }
        foreach (var (itemId, details) in wanted)
            tour.Inclusions.Add(new TourInclusion { TourInclusionId = Guid.CreateVersion7(), TourId = tour.TourId, InclusionItemId = itemId, Details = details });
    }

    private static void ApplyDays(OperationCalendar c, ScheduleDays d)
    {
        c.Monday = d.Monday; c.Tuesday = d.Tuesday; c.Wednesday = d.Wednesday; c.Thursday = d.Thursday;
        c.Friday = d.Friday; c.Saturday = d.Saturday; c.Sunday = d.Sunday;
    }

    private PriceHistory NewPriceHistory(TourSchedule s, decimal? previous, string? reason) => new()
    {
        PriceHistoryId = Guid.CreateVersion7(),
        TourScheduleId = s.TourScheduleId,
        PreviousPrice = previous,
        NewPrice = s.CurrentPrice,
        CurrencyCode = s.CurrencyCode,
        EffectiveFrom = clock.UtcNow,
        ChangedBy = user.UserId ?? Guid.Empty,
        Reason = reason?.Trim(),
    };

    private static void Validate(TourRequest r) => new Validator()
        .Required(r.Code, "code", 50)
        .Required(r.Name, "name", 100)
        .Check(r.DurationMinutes > 0, "durationMinutes", "Must be more than 0.")
        .MaxLength(r.Restrictions, "restrictions", 1000)
        .MaxLength(r.Recommendations, "recommendations", 1000)
        .ThrowIfInvalid();

    private static TimeOnly ValidateSchedule(ScheduleRequest r)
    {
        var ok = TimeOnly.TryParseExact(r.StartTime ?? "", ["HH:mm", "HH:mm:ss"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var start);
        new Validator()
            .Check(ok, "startTime", "Use HH:mm, like 08:30.")
            .Check(r.Capacity > 0, "capacity", "Must be more than 0.")
            .Check(r.Price >= 0, "price", "Can't be negative.")
            .Currency(r.CurrencyCode, "currencyCode")
            .Check(r.Days is { Any: true }, "days", "Pick at least one day of the week.")
            .MaxLength(r.PriceChangeReason, "priceChangeReason", 500)
            .ThrowIfInvalid();
        return start;
    }

    /// <summary>Las reservantes pueden ver tours aliados, pero solo la operadora dueña los modifica.</summary>
    private async Task<Tour> LoadOwnTourAsync(Guid id, CancellationToken ct)
    {
        var tour = await db.Tours.FirstOrDefaultAsync(t => t.TourId == id, ct) ?? throw new NotFoundException("Tour");
        user.EnsureCompany(tour.OperatorCompanyId);
        return tour;
    }

    private async Task<TourSchedule> LoadOwnScheduleAsync(Guid id, CancellationToken ct)
    {
        var schedule = await db.TourSchedules.Include(s => s.Tour).Include(s => s.OperationCalendar)
            .FirstOrDefaultAsync(s => s.TourScheduleId == id, ct) ?? throw new NotFoundException("Schedule");
        user.EnsureCompany(schedule.Tour!.OperatorCompanyId);
        return schedule;
    }

    private async Task EnsureUniqueCodeAsync(Guid operatorId, string code, Guid? exceptId, CancellationToken ct)
    {
        if (await db.Tours.IgnoreQueryFilters().AnyAsync(t => t.OperatorCompanyId == operatorId && t.Code == code && t.TourId != exceptId, ct))
            throw new ConflictException("duplicate_code", $"This operator already has a tour with code '{code}'.");
    }

    private async Task EnsureNoUpcomingReservationsAsync(IReadOnlyCollection<Guid> scheduleIds, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(clock.UtcNow);
        var held = await SeatCounter.HeldAsync(db, scheduleIds, today, DateOnly.MaxValue, null, ct);
        if (held.Count > 0)
            throw new ConflictException("has_reservations", "There are upcoming reservations. Cancel or complete them first, or block the schedule instead.");
    }
}
