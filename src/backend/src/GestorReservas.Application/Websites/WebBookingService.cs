using System.Globalization;
using GestorReservas.Application.Abstractions;
using GestorReservas.Application.Common;
using GestorReservas.Application.Reservations;
using GestorReservas.Domain.Common;
using GestorReservas.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace GestorReservas.Application.Websites;

/// <summary>Result: created, review, updated, duplicate o ignored.</summary>
public sealed record ReceivedBooking(string Reference, string Result, string? Issue = null);

/// <param name="Fields">Todo lo que mandó la web.</param>
/// <param name="SentPrice">La web mandó un precio. Si UnitPrice (por persona) es null, no se entiende y hay que indicarlo.</param>
public sealed record WebBookingDto(
    Guid WebsiteBookingId, Guid WebsiteConnectionId, string WebsiteName, string Reference, DateTime ReceivedAt, string Status,
    string? Issue, string? IssueDetail, Guid? ReservationId, string? Product, DateOnly? TourDate, string? StartTime, int? People,
    string? FirstName, string? LastName, string? Email, string? Phone, string? Notes, string? Pickup,
    Guid? TourId, Guid? TourScheduleId, IReadOnlyDictionary<string, string> Fields, bool SentPrice, decimal? UnitPrice, string? CurrencyCode);

/// <summary>
/// Los datos corregidos por una persona para crear la reserva. PickupTime solo la pone la operadora. UnitPrice es el precio
/// por persona de la web; sin él se usa el del tour. CurrencyCode null: la moneda del tour.
/// </summary>
public sealed record CompleteWebBookingRequest(
    Guid TourScheduleId, DateOnly TourDate, int People, string FirstName, string LastName, string? Email, string? Phone, string? Notes,
    PickupRequest? Pickup, string? PickupTime = null, decimal? UnitPrice = null, string? CurrencyCode = null);

/// <summary>
/// Otra petición ya creó la reserva. No es AppException a propósito: la transacción se deshizo y no se debe guardar nada más
/// con este contexto.
/// </summary>
public sealed class WebBookingTakenException() : Exception("This booking already has a reservation.");

/// <summary>
/// Reservas que mandan las webs conectadas (bloque 12). Cada una se guarda primero y luego se intenta crear con las mismas
/// reglas que una hecha a mano (cupo, calendario, alianza, crédito). Si no se puede, queda en REVIEW con el motivo.
/// </summary>
public sealed class WebBookingService(IAppDbContext db, ICurrentUser user, ReservationService reservations, IClock clock)
{
    public static class Issues
    {
        /// <summary>Se guardó pero no se terminó de procesar (por ejemplo, se cayó el servidor).</summary>
        public const string Processing = "processing";
        public const string MissingProduct = "missing_product";
        public const string MissingDate = "missing_date";
        public const string MissingPeople = "missing_people";
        public const string MissingName = "missing_name";
        public const string MissingPickup = "missing_pickup";
        public const string NotMapped = "product_not_mapped";
        public const string ScheduleUnknown = "schedule_unknown";
        /// <summary>No se sabe si el precio es por persona o el total, o no se entiende.</summary>
        public const string PriceUnclear = "price_unclear";
        public const string Changed = "changed_on_site";
        public const string Cancelled = "cancelled_on_site";

        /// <summary>Se pueden resolver solas cuando el administrador indica los campos o el tour del producto.</summary>
        public static readonly string[] Retryable = [Processing, MissingProduct, MissingDate, MissingPeople, MissingName, MissingPickup, NotMapped, ScheduleUnknown, PriceUnclear];
    }

    // ---------- Recibir ----------

    /// <summary>La conexión de una dirección privada. Null si no existe, se eliminó o está pausada.</summary>
    public async Task<WebsiteConnection?> FindByKeyAsync(string key, CancellationToken ct)
    {
        var hash = WebOrderReader.Hash(key);
        return await db.WebsiteConnections.IgnoreQueryFilters([QueryFilters.Tenant]).AsNoTracking()
            .FirstOrDefaultAsync(c => c.KeyHash == hash && c.IsActive, ct);
    }

    /// <summary>La petición ya actúa por la empresa de la web (ver WebsiteEndpoints), así que rigen los mismos filtros que con un usuario.</summary>
    public async Task<IReadOnlyList<ReceivedBooking>> ReceiveAsync(WebsiteConnection site, string body, string? contentType, CancellationToken ct)
    {
        var orders = WebOrderReader.Parse(body, contentType, WebsiteService.MapOf(site))
            ?? throw new ValidationException(new Dictionary<string, string[]> { ["body"] = ["Send the booking as JSON or as a form."] });
        var results = new List<ReceivedBooking>();
        foreach (var order in orders)
        {
            // El mensaje de prueba que manda WooCommerce al guardar el webhook.
            if (order.Fields.Count == 0 || (order.Fields.Count == 1 && order.Fields.ContainsKey("webhook_id")))
                continue;
            results.Add(await ReceiveOneAsync(site, order, ct));
        }
        return results;
    }

    private async Task<ReceivedBooking> ReceiveOneAsync(WebsiteConnection site, RawOrder order, CancellationToken ct)
    {
        var cancelled = WebOrderReader.IsCancelled(order.SiteStatus);
        var existing = await db.WebsiteBookings.Include(b => b.Reservation!).ThenInclude(r => r.ReservationStatus)
            .FirstOrDefaultAsync(b => b.WebsiteConnectionId == site.WebsiteConnectionId && b.ExternalReference == order.Reference, ct);
        ReceivedBooking Result(string result, WebsiteBooking? b = null) => new(order.Reference, result, b?.Issue);

        if (existing is null)
        {
            if (cancelled || WebOrderReader.IsNotReady(order))
                return Result("ignored");
            var booking = new WebsiteBooking
            {
                WebsiteBookingId = Guid.CreateVersion7(),
                WebsiteConnectionId = site.WebsiteConnectionId,
                CompanyId = site.CompanyId,
                ExternalReference = order.Reference,
                ReceivedAt = clock.UtcNow,
                Status = Codes.WebBooking.Review,
                Issue = Issues.Processing,
                Payload = WebOrderReader.ToJson(order.Fields),
            };
            db.WebsiteBookings.Add(booking);
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException)
            {
                // La misma reserva llegó dos veces a la vez. La web reintenta y la encuentra ya guardada.
                throw new ConflictException("already_receiving", "This booking is already being received. Try again.");
            }
            await ProcessAsync(booking, site, ct);
            return Result(booking.Status == Codes.WebBooking.Created ? "created" : "review", booking);
        }

        // Ya se había recibido: puede ser un reintento, un cambio o una cancelación en la web.
        var old = WebOrderReader.FromStored(existing.Payload);
        var map = WebsiteService.MapOf(site);
        var before = WebOrderReader.Extract(old, map, site.DateOrder);
        var after = WebOrderReader.Extract(order.Fields, map, site.DateOrder);
        var wasCancelled = existing.Issue == Issues.Cancelled || WebOrderReader.IsCancelled(WebOrderReader.StatusOf(old, map));

        if (existing.ReservationId is null)
        {
            if (existing.Status == Codes.WebBooking.Discarded && (cancelled || before == after))
                return Result("duplicate");
            if (!cancelled && before == after && !wasCancelled && existing.Issue != Issues.Processing)
                return Result("duplicate", existing);
            if (WebOrderReader.IsNotReady(order))
                return Result("ignored", existing);
            existing.Payload = WebOrderReader.ToJson(order.Fields);
            existing.Status = Codes.WebBooking.Review;
            existing.Issue = cancelled ? Issues.Cancelled : Issues.Processing;
            existing.IssueDetail = null;
            await db.SaveChangesAsync(ct);
            if (!cancelled)
                await ProcessAsync(existing, site, ct);
            return Result(existing.Status == Codes.WebBooking.Created ? "created" : "review", existing);
        }

        var closedHere = existing.Reservation!.ReservationStatus!.Code is Codes.Reservation.Cancelled or Codes.Reservation.Rejected;
        var changed = before with { Notes = null } != after with { Notes = null };
        if (cancelled ? wasCancelled : !changed || WebOrderReader.IsNotReady(order))
            return Result("duplicate", existing);
        // La reserva no se toca sola: puede haber cargos o cupos de por medio. Una persona la revisa.
        existing.Payload = WebOrderReader.ToJson(order.Fields);
        if (!closedHere)
        {
            existing.Status = Codes.WebBooking.Review;
            existing.Issue = cancelled ? Issues.Cancelled : Issues.Changed;
            existing.IssueDetail = null;
        }
        await db.SaveChangesAsync(ct);
        return Result("updated", existing);
    }

    // ---------- Crear la reserva ----------

    private async Task ProcessAsync(WebsiteBooking booking, WebsiteConnection site, CancellationToken ct)
    {
        var order = WebOrderReader.Extract(WebOrderReader.FromStored(booking.Payload), WebsiteService.MapOf(site), site.DateOrder);
        booking.ExternalProduct = order.Product;
        var (tour, schedule) = await FindTourAsync(site.WebsiteConnectionId, order, ct);
        var issue = order.Product is null ? Issues.MissingProduct
            : tour is null ? Issues.NotMapped
            : order.Date is null ? Issues.MissingDate
            : order.People is null ? Issues.MissingPeople
            : order.FirstName is null ? Issues.MissingName
            : schedule is null ? Issues.ScheduleUnknown
            : tour.OffersPickup && order.Pickup is null ? Issues.MissingPickup
            : order.Price is not null && order.Price.UnitFor(order.People.Value) is null ? Issues.PriceUnclear
            : null;
        string? detail = null;
        if (issue is null)
        {
            var pickup = tour!.OffersPickup ? new PickupRequest(Codes.Pickup.Custom, order.Pickup, null) : null;
            try
            {
                await CreateAsync(booking, site, new CompleteWebBookingRequest(schedule!.Value, order.Date!.Value, order.People!.Value,
                    order.FirstName!, order.LastName ?? "", order.Email, order.Phone, order.Notes, pickup,
                    UnitPrice: order.Price?.UnitFor(order.People.Value), CurrencyCode: order.Price?.CurrencyCode), ct);
                return;
            }
            catch (AppException e)
            {
                issue = e.Code;
                detail = e is ValidationException v ? string.Join(" ", v.Errors.Select(x => $"{x.Key}: {string.Join(" ", x.Value)}")) : e.Message;
            }
        }
        booking.Status = Codes.WebBooking.Review;
        booking.Issue = WebOrderReader.Cut(issue, 50);
        booking.IssueDetail = WebOrderReader.Cut(detail, 500);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>El tour del producto y su horario: el indicado, el de la hora que mandó la web, o el único activo.</summary>
    private async Task<(Tour? Tour, Guid? ScheduleId)> FindTourAsync(Guid siteId, WebOrder order, CancellationToken ct)
    {
        if (order.Product is null) return (null, null);
        var product = await db.WebsiteProducts.AsNoTracking()
            .FirstOrDefaultAsync(p => p.WebsiteConnectionId == siteId && p.ExternalProduct == order.Product, ct);
        if (product is null) return (null, null);
        var tour = await db.Tours.AsNoTracking().FirstOrDefaultAsync(t => t.TourId == product.TourId, ct);
        if (tour is null || product.TourScheduleId is not null) return (tour, product.TourScheduleId);
        var schedules = await db.TourSchedules.Where(s => s.TourId == tour.TourId && s.ScheduleStatus!.Code == Codes.Status.Active)
            .Select(s => new { s.TourScheduleId, s.StartTime }).ToListAsync(ct);
        var matches = order.Time is { } time ? schedules.Where(s => s.StartTime == time).ToList() : schedules;
        return (tour, matches.Count == 1 ? matches[0].TourScheduleId : null);
    }

    private async Task<ReservationDto> CreateAsync(WebsiteBooking booking, WebsiteConnection site, CompleteWebBookingRequest r, CancellationToken ct)
    {
        new Validator().Check(r.People is >= 1 and <= ReservationService.MaxParticipants, "people", $"Between 1 and {ReservationService.MaxParticipants}.")
            .Check(r.UnitPrice is null or (> 0 and < 1_000_000_000m), "unitPrice", "Must be greater than zero.")
            .Check(string.IsNullOrWhiteSpace(r.CurrencyCode) || (r.CurrencyCode.Length == 3 && r.CurrencyCode.All(char.IsAsciiLetter)), "currencyCode", "Use a 3-letter code.")
            .ThrowIfInvalid();
        // La web solo da los datos de quien reserva; los demás se completan después si hace falta.
        var people = new List<ParticipantRequest>
        {
            new(r.FirstName, string.IsNullOrWhiteSpace(r.LastName) ? "-" : r.LastName, string.IsNullOrWhiteSpace(r.Email) ? null : r.Email, r.Phone, r.Notes),
        };
        for (var i = 2; i <= r.People; i++) people.Add(new("Acompañante", (i - 1).ToString(CultureInfo.InvariantCulture), null, null, null));

        var online = site.PaymentMode == Codes.WebsitePayment.PaidOnline;
        var origin = new WebsiteOrigin(site.Name, r.UnitPrice is { } p ? Math.Round(p, 2, MidpointRounding.AwayFromZero) : null,
            string.IsNullOrWhiteSpace(r.CurrencyCode) ? null : r.CurrencyCode.ToUpperInvariant(), async (reservation, tct) =>
        {
            // Bloquea la fila hasta el final de la transacción: si otra persona ya la creó, esta reserva se deshace.
            var free = await db.WebsiteBookings.Where(b => b.WebsiteBookingId == booking.WebsiteBookingId && b.ReservationId == null)
                .ExecuteUpdateAsync(s => s.SetProperty(b => b.UpdatedAt, clock.UtcNow), tct);
            if (free == 0) throw new WebBookingTakenException();
            booking.ReservationId = reservation.ReservationId;
            booking.Status = Codes.WebBooking.Created;
            booking.Issue = null;
            booking.IssueDetail = null;
            booking.PaidAmount = online ? reservation.PriceSnapshot * reservation.NumberOfParticipants : null;
            await db.SaveChangesAsync(tct);
        });
        return await reservations.CreateAsync(new CreateReservationRequest(r.TourScheduleId, r.TourDate, site.BranchId, people,
            online ? Codes.PaymentMode.FullAtTour : site.PaymentMode, r.Pickup, r.PickupTime), origin, ct);
    }

    // ---------- Revisar ----------

    public async Task<PagedResult<WebBookingDto>> ListAsync(Guid companyId, string? status, PageQuery page, CancellationToken ct)
    {
        user.EnsureCompany(companyId);
        var q = db.WebsiteBookings.AsNoTracking().Where(b => b.CompanyId == companyId);
        if (!string.IsNullOrWhiteSpace(status)) q = q.Where(b => b.Status == status.ToUpper());
        var total = await q.CountAsync(ct);
        var rows = await q.OrderByDescending(b => b.ReceivedAt).Skip(page.Skip).Take(page.SafeSize).ToListAsync(ct);
        var sites = await db.WebsiteConnections.IgnoreQueryFilters([QueryFilters.SoftDelete]).AsNoTracking()
            .Where(c => c.CompanyId == companyId).ToDictionaryAsync(c => c.WebsiteConnectionId, ct);
        var items = new List<WebBookingDto>();
        foreach (var b in rows) items.Add(await ToDtoAsync(b, sites[b.WebsiteConnectionId], ct));
        return new(items, total, page.SafePage, page.SafeSize);
    }

    /// <summary>Una persona corrige los datos y crea la reserva.</summary>
    public async Task<ReservationDto> CompleteAsync(Guid id, CompleteWebBookingRequest r, CancellationToken ct)
    {
        var booking = await LoadAsync(id, ct);
        if (booking.ReservationId is not null)
            throw AlreadyCreated();
        try
        {
            return await CreateAsync(booking, await SiteAsync(booking, ct), r, ct);
        }
        catch (WebBookingTakenException)
        {
            throw AlreadyCreated();
        }
    }

    private static ConflictException AlreadyCreated() => new("already_created", "This booking already has a reservation.");

    /// <summary>Cierra la revisión: descarta una que no será reserva, o marca como vista una que cambió en la web.</summary>
    public async Task ResolveAsync(Guid id, CancellationToken ct)
    {
        var booking = await LoadAsync(id, ct);
        if (booking.Status != Codes.WebBooking.Review)
            throw new BusinessRuleException("not_in_review", "This booking isn't waiting for review.");
        booking.Status = booking.ReservationId is null ? Codes.WebBooking.Discarded : Codes.WebBooking.Created;
        booking.Issue = null;
        booking.IssueDetail = null;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Vuelve a intentar las que esperaban un dato que el administrador acaba de indicar. Devuelve cuántas se crearon.</summary>
    public async Task<int> RetryAsync(Guid siteId, CancellationToken ct)
    {
        var site = await db.WebsiteConnections.AsNoTracking().FirstOrDefaultAsync(c => c.WebsiteConnectionId == siteId, ct) ?? throw new NotFoundException("Website");
        var waiting = await db.WebsiteBookings.Where(b => b.WebsiteConnectionId == siteId && b.Status == Codes.WebBooking.Review
            && b.ReservationId == null && Issues.Retryable.Contains(b.Issue!)).OrderBy(b => b.ReceivedAt).Take(200).ToListAsync(ct);
        foreach (var b in waiting) await ProcessAsync(b, site, ct);
        return waiting.Count(b => b.Status == Codes.WebBooking.Created);
    }

    private async Task<WebsiteBooking> LoadAsync(Guid id, CancellationToken ct) =>
        await db.WebsiteBookings.FirstOrDefaultAsync(b => b.WebsiteBookingId == id, ct) ?? throw new NotFoundException("Booking");

    /// <summary>También si la web ya se eliminó: lo que quedó por revisar se puede terminar.</summary>
    private Task<WebsiteConnection> SiteAsync(WebsiteBooking b, CancellationToken ct) =>
        db.WebsiteConnections.IgnoreQueryFilters([QueryFilters.SoftDelete]).AsNoTracking().FirstAsync(c => c.WebsiteConnectionId == b.WebsiteConnectionId, ct);

    private async Task<WebBookingDto> ToDtoAsync(WebsiteBooking b, WebsiteConnection site, CancellationToken ct)
    {
        var fields = WebOrderReader.FromStored(b.Payload);
        var o = WebOrderReader.Extract(fields, WebsiteService.MapOf(site), site.DateOrder);
        var (tour, schedule) = b.Status == Codes.WebBooking.Review && b.ReservationId is null ? await FindTourAsync(site.WebsiteConnectionId, o, ct) : (null, null);
        return new WebBookingDto(b.WebsiteBookingId, b.WebsiteConnectionId, site.Name, b.ExternalReference, b.ReceivedAt, b.Status,
            b.Issue, b.IssueDetail, b.ReservationId, o.Product, o.Date, o.Time?.ToString("HH:mm", CultureInfo.InvariantCulture), o.People,
            o.FirstName, o.LastName, o.Email, o.Phone, o.Notes, o.Pickup, tour?.TourId, schedule, fields,
            o.Price is not null, o.People is { } n ? o.Price?.UnitFor(n) : null, o.Price?.CurrencyCode);
    }
}
