using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using GestorReservas.Application.Common;
using GestorReservas.Application.Reports;
using GestorReservas.Application.Reservations;
using GestorReservas.Application.Tours;
using GestorReservas.Application.Websites;
using GestorReservas.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static GestorReservas.Tests.DatabaseFixture;

namespace GestorReservas.Tests;

/// <summary>Lectura de lo que mandan las webs, sin base de datos.</summary>
public sealed class WebOrderReaderTests
{
    private static readonly Dictionary<string, string> NoMap = [];

    private static WebOrder Read(string body, string type = "application/json", Dictionary<string, string>? map = null, string order = "DMY") =>
        WebOrderReader.Extract(Assert.Single(WebOrderReader.Parse(body, type, map ?? NoMap)!).Fields, map ?? NoMap, order);

    [Fact]
    public void Spanish_form_is_recognized()
    {
        var o = Read("Tour=Volc%C3%A1n+Arenal&Fecha+del+tour=05%2F01%2F2027&Hora=8%3A30+a.+m.&N%C3%BAmero+de+personas=2+personas&Nombre=Ana+Mora+Solano&Correo=ana%40x.test&Tel%C3%A9fono=8888",
            "application/x-www-form-urlencoded");
        Assert.Equal(new WebOrder("Volcán Arenal", new(2027, 1, 5), new(8, 30), 2, "Ana", "Mora Solano", "ana@x.test", "8888", null, null), o);
    }

    [Fact]
    public void Customer_name_is_not_confused_with_the_product_name()
    {
        var o = Read("""{"product":{"name":"Kayak"},"customer":{"name":"Luis Rojas"},"date":"2027-01-05T09:00:00","guests":3}""");
        Assert.Equal(("Kayak", "Luis", "Rojas", 3), (o.Product, o.FirstName, o.LastName, o.People));
        Assert.Equal((new DateOnly(2027, 1, 5), new TimeOnly(9, 0)), (o.Date!.Value, o.Time!.Value));
    }

    [Theory]
    [InlineData("05/01/2027", "DMY", "2027-01-05")]
    [InlineData("05/01/2027", "MDY", "2027-05-01")]
    [InlineData("25/01/2027", "MDY", null)]
    [InlineData("5 de enero de 2027", "DMY", "2027-01-05")]
    [InlineData("January 5, 2027", "DMY", "2027-01-05")]
    [InlineData("2027-01-05T03:00:00Z", "DMY", null)] // en Costa Rica todavía es el 4: lo revisa una persona
    [InlineData("mañana", "DMY", null)]
    public void Dates(string text, string order, string? expected) =>
        Assert.Equal(expected, WebOrderReader.ParseDate(text, order, out _)?.ToString("yyyy-MM-dd"));

    [Fact]
    public void Ambiguous_people_are_left_for_review() => Assert.Null(Read("""{"personas":"2 adultos, 1 niño"}""").People);

    [Fact]
    public void Field_map_wins_and_never_falls_back_to_a_guess()
    {
        Dictionary<string, string> map = new() { ["date"] = "campo_7" };
        Assert.Equal(new DateOnly(2027, 2, 3), Read("""{"fecha":"2027-01-01","campo_7":"2027-02-03"}""", map: map).Date);
        Assert.Null(Read("""{"fecha":"2027-01-01"}""", map: map).Date);
    }

    [Fact]
    public void Woocommerce_order_gives_one_booking_per_line()
    {
        var orders = WebOrderReader.Parse(WebsiteTests.Woo(77, "processing", "2027-01-05", ("Volcán", 2), ("Kayak", 1)), "application/json", NoMap)!;
        Assert.Equal(["77-1", "77-2"], orders.Select(o => o.Reference));
        var second = WebOrderReader.Extract(orders[1].Fields, NoMap, "DMY");
        Assert.Equal(("Kayak", 1, "Ana", "Mora"), (second.Product, second.People, second.FirstName, second.LastName));
        Assert.Equal(new DateOnly(2027, 1, 5), second.Date);
        Assert.Equal((77m, "USD"), (second.Price!.UnitFor(1), second.Price.CurrencyCode));
    }

    [Theory]
    [InlineData("""{"total":"$130.00","personas":2}""", "65", null)]
    [InlineData("""{"precio_total":"₡70.000,00","personas":2}""", "35000", "CRC")]
    [InlineData("""{"price_per_person":65,"currency":"usd","people":2}""", "65", "USD")]
    [InlineData("""{"price":{"total":100,"currency":"EUR"},"pax":3}""", "33.33", "EUR")]
    [InlineData("""{"precio":"80","personas":1}""", "80", null)]
    [InlineData("""{"precio":"80","personas":2}""", null, null)] // ¿por persona o total?
    [InlineData("""{"total":"1.250","personas":1}""", null, null)]
    [InlineData("""{"total":0,"personas":1}""", null, null)]
    [InlineData("""{"total":50,"currency":"pesos","personas":1}""", null, null)]
    public void Price_per_person(string body, string? unit, string? currency)
    {
        var o = Read(body);
        Assert.NotNull(o.Price);
        Assert.Equal(unit, o.Price.UnitFor(o.People!.Value)?.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(currency, o.Price.CurrencyCode);
    }

    [Fact]
    public void Totals_of_other_things_are_not_the_price() =>
        Assert.Null(Read("""{"guests":{"total":3},"tax":{"amount":5},"deposit":{"amount":20}}""").Price);

    [Fact]
    public void A_form_id_is_not_a_booking_number()
    {
        var a = WebOrderReader.Parse("""{"id":5,"nombre":"Ana"}""", null, NoMap)![0].Reference;
        var b = WebOrderReader.Parse("""{"id":5,"nombre":"Luis"}""", null, NoMap)![0].Reference;
        Assert.NotEqual(a, b);
    }

    [Theory]
    [InlineData("hola")]
    [InlineData("")]
    [InlineData("3")]
    public void Anything_else_is_rejected(string body) => Assert.Null(WebOrderReader.Parse(body, "text/plain", NoMap));
}

/// <summary>Bloque 12: las webs de las empresas mandan sus reservas a una dirección privada.</summary>
[Collection(DatabaseCollection.Name)]
public sealed class WebsiteTests(DatabaseFixture fx) : IAsyncLifetime
{
    private static readonly DateOnly Day = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(20);

    public Task InitializeAsync() { fx.Clock.Reset(); return Task.CompletedTask; }
    public Task DisposeAsync() { fx.Clock.Reset(); return Task.CompletedTask; }

    public static string Woo(int id, string status, string date, params (string Name, int Qty)[] lines) => JsonSerializer.Serialize(new
    {
        currency = "USD", total = "999.00",
        id, status, date_created = "2026-12-30T10:00:00", customer_note = "",
        billing = new { first_name = "Ana", last_name = "Mora", email = "ana@cliente.test", phone = "8888-0000" },
        line_items = lines.Select((l, i) => new
        {
            id = i + 1, name = l.Name, product_id = 10 + i, quantity = l.Qty, total = (l.Qty * 70).ToString() + ".00", total_tax = (l.Qty * 7).ToString() + ".00",
            meta_data = new[] { new { id = 1, key = "Fecha", value = date } },
        }),
    });

    private sealed record Reply(List<ReceivedBooking> Bookings);

    private async Task<(HttpStatusCode Status, List<ReceivedBooking> Bookings)> SendAsync(string key, string body, string type = "application/json")
    {
        var r = await fx.Factory.CreateClient().PostAsync($"/api/web/{key}", new StringContent(body, Encoding.UTF8, type));
        return (r.StatusCode, r.IsSuccessStatusCode ? (await r.Content.ReadFromJsonAsync<Reply>())!.Bookings : []);
    }

    private async Task<ReceivedBooking> SendOneAsync(string key, string body)
    {
        var (status, bookings) = await SendAsync(key, body);
        Assert.Equal(HttpStatusCode.OK, status);
        return Assert.Single(bookings);
    }

    private static string Json(string reference, string product, DateOnly? date = null, int people = 2, string? status = null, string? hotel = null, object? total = null, string? currency = null, object? precio = null) =>
        JsonSerializer.Serialize(new { bookingId = reference, producto = product, fecha = (date ?? Day).ToString("yyyy-MM-dd"), personas = people,
            nombre = "Ana Mora", correo = "ana@cliente.test", status, hotel, total, currency, precio });

    private async Task<(HttpClient Admin, WebsiteDto Site, string Key)> ConnectAsync(string mode = "FULL_AT_TOUR", bool reservant = false)
    {
        var admin = await fx.ClientAsync(reservant ? "admin.b@test.local" : "admin.a@test.local");
        var created = await PostAsync<WebsiteKeyDto>(admin, $"/api/companies/{(reservant ? fx.Data.CompanyB : fx.Data.CompanyA)}/websites",
            new WebsiteRequest("Web " + Guid.NewGuid().ToString("N")[..6], "https://www.example.com", reservant ? fx.Data.BranchB1 : fx.Data.BranchA1, mode));
        return (admin, created.Website, created.Key);
    }

    private static Task<WebsiteDto> MapAsync(HttpClient admin, WebsiteDto site, string product, ScheduleDto s, bool fixedSchedule = true) =>
        PutAsync<WebsiteDto>(admin, $"/api/websites/{site.WebsiteConnectionId}/products",
            new WebsiteProductRequest(product, s.TourId, fixedSchedule ? s.TourScheduleId : null));

    private static async Task<WebBookingDto> BookingAsync(HttpClient client, WebsiteDto site, string reference) =>
        (await client.GetFromJsonAsync<PagedResult<WebBookingDto>>($"/api/companies/{site.CompanyId}/web-bookings?pageSize=200"))!.Items
            .Single(b => b.WebsiteConnectionId == site.WebsiteConnectionId && b.Reference == reference);

    private async Task<int> CountAsync(Guid scheduleId)
    {
        using var scope = fx.Factory.Services.CreateScope();
        return await fx.NewDbContext(scope).Reservations.IgnoreQueryFilters().CountAsync(r => r.TourScheduleId == scheduleId);
    }

    [Fact]
    public async Task Operator_site_booking_becomes_a_confirmed_direct_reservation()
    {
        var s = await fx.NewScheduleAsync(10);
        var (admin, site, key) = await ConnectAsync();
        await MapAsync(admin, site, "Volcán", s);
        Assert.Equal("created", (await SendOneAsync(key, Json("A-1", "Volcán"))).Result);

        var b = await BookingAsync(admin, site, "A-1");
        Assert.Equal(Codes.WebBooking.Created, b.Status);
        var r = (await admin.GetFromJsonAsync<ReservationDto>($"/api/reservations/{b.ReservationId}"))!;
        Assert.Equal((Codes.Reservation.Confirmed, 2, 100m), (r.Status, r.NumberOfParticipants, r.Payment.DueAtTour));
        Assert.Null(r.AllianceId);
        Assert.Equal((site.Name, "A-1"), (r.Website!.Name, r.Website.Reference));
        Assert.Contains(site.Name, r.History[0].Notes);

        using var scope = fx.Factory.Services.CreateScope();
        var db = fx.NewDbContext(scope);
        Assert.Contains("RESERVATION_CONFIRMED_CUSTOMER:ana@cliente.test", await db.Notifications.IgnoreQueryFilters()
            .Where(n => n.ReservationId == r.ReservationId).Select(n => n.NotificationTemplate!.EventType + ":" + n.Recipient).ToListAsync());
        var log = await db.AuditLogs.IgnoreQueryFilters().SingleAsync(a => a.EntityName == "Reservation" && a.RecordId == r.ReservationId.ToString() && a.Action == "CREATE");
        Assert.Equal(("INTEGRATION", (Guid?)fx.Data.CompanyA), (log.ActorType, log.CompanyId));
        // Los datos que manda la web no quedan copiados en la bitácora.
        Assert.False(await db.AuditLogs.IgnoreQueryFilters().AnyAsync(a => a.EntityName.StartsWith("Website") && a.NewValues!.Contains("ana@cliente")));
    }

    [Fact]
    public async Task Retries_never_duplicate_and_changes_are_flagged_not_applied()
    {
        var s = await fx.NewScheduleAsync(10);
        var (admin, site, key) = await ConnectAsync();
        await MapAsync(admin, site, "Volcán", s);
        await SendOneAsync(key, Json("R-1", "Volcán"));
        Assert.Equal("duplicate", (await SendOneAsync(key, Json("R-1", "Volcán"))).Result);

        Assert.Equal(("updated", "changed_on_site"), await Two(Json("R-1", "Volcán", people: 4)));
        var b = await BookingAsync(admin, site, "R-1");
        Assert.Equal(2, (await admin.GetFromJsonAsync<ReservationDto>($"/api/reservations/{b.ReservationId}"))!.NumberOfParticipants);
        (await admin.PostAsJsonAsync($"/api/web-bookings/{b.WebsiteBookingId}/resolve", new { })).EnsureSuccessStatusCode();
        Assert.Equal(Codes.WebBooking.Created, (await BookingAsync(admin, site, "R-1")).Status);

        var cancel = Json("R-1", "Volcán", people: 4, status: "cancelled");
        Assert.Equal(("updated", "cancelled_on_site"), await Two(cancel));
        Assert.Equal("duplicate", (await SendOneAsync(key, cancel)).Result);
        Assert.Equal(1, await CountAsync(s.TourScheduleId));

        async Task<(string, string?)> Two(string body) { var x = await SendOneAsync(key, body); return (x.Result, x.Issue); }
    }

    [Fact]
    public async Task Unmapped_product_waits_and_is_created_when_the_admin_picks_the_tour()
    {
        var s = await fx.NewScheduleAsync(10);
        var (admin, site, key) = await ConnectAsync();
        var r = await SendOneAsync(key, Json("U-1", "Tour nuevo"));
        Assert.Equal(("review", "product_not_mapped"), (r.Result, r.Issue));
        await MapAsync(admin, site, "Tour nuevo", s);
        Assert.Equal(Codes.WebBooking.Created, (await BookingAsync(admin, site, "U-1")).Status);
    }

    [Fact]
    public async Task Unknown_field_names_wait_until_the_admin_says_which_is_which()
    {
        var s = await fx.NewScheduleAsync(10);
        var (admin, site, key) = await ConnectAsync();
        await MapAsync(admin, site, "Volcán", s);
        Assert.Equal("missing_date", (await SendOneAsync(key, JsonSerializer.Serialize(new { bookingId = "F-1", tour = "Volcán", campo_7 = Day.ToString("yyyy-MM-dd"), pax = 1, nombre = "Ana Mora" }))).Issue);
        var current = (await admin.GetFromJsonAsync<List<WebsiteDto>>($"/api/companies/{site.CompanyId}/websites"))!.Single(w => w.WebsiteConnectionId == site.WebsiteConnectionId);
        Assert.Contains("campo_7", current.LastFields.Keys);
        await PutAsync<WebsiteDto>(admin, $"/api/websites/{site.WebsiteConnectionId}",
            new WebsiteRequest(site.Name, site.Url, site.BranchId, site.PaymentMode, FieldMap: new Dictionary<string, string> { ["date"] = "campo_7" }));
        Assert.Equal(Codes.WebBooking.Created, (await BookingAsync(admin, site, "F-1")).Status);
    }

    [Fact]
    public async Task Full_tour_waits_and_an_operator_moves_it_to_another_date()
    {
        var s = await fx.NewScheduleAsync(2);
        var (admin, site, key) = await ConnectAsync();
        await MapAsync(admin, site, "Volcán", s);
        await SendOneAsync(key, Json("N-1", "Volcán"));
        Assert.Equal("no_availability", (await SendOneAsync(key, Json("N-2", "Volcán"))).Issue);

        var op = await fx.ClientAsync("operator.a@test.local");
        var b = await BookingAsync(op, site, "N-2");
        var body = new CompleteWebBookingRequest(s.TourScheduleId, Day, 2, "Ana", "Mora", null, null, null, null);
        Assert.Equal(HttpStatusCode.Conflict, (await op.PostAsJsonAsync($"/api/web-bookings/{b.WebsiteBookingId}/create", body)).StatusCode);
        var done = await PostAsync<ReservationDto>(op, $"/api/web-bookings/{b.WebsiteBookingId}/create", body with { TourDate = Day.AddDays(1) });
        Assert.Equal(site.Name, done.Website!.Name);
        Assert.Equal(HttpStatusCode.Conflict, (await op.PostAsJsonAsync($"/api/web-bookings/{b.WebsiteBookingId}/create", body with { TourDate = Day.AddDays(2) })).StatusCode);
        Assert.Equal(2, await CountAsync(s.TourScheduleId));
    }

    [Fact]
    public async Task Two_people_completing_the_same_booking_create_one_reservation()
    {
        var s = await fx.NewScheduleAsync(10);
        var (admin, site, key) = await ConnectAsync();
        await SendOneAsync(key, Json("C-1", "Sin tour"));
        var b = await BookingAsync(admin, site, "C-1");
        var body = new CompleteWebBookingRequest(s.TourScheduleId, Day, 1, "Ana", "Mora", null, null, null, null);
        var all = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => admin.PostAsJsonAsync($"/api/web-bookings/{b.WebsiteBookingId}/create", body)));
        Assert.Equal(1, all.Count(r => r.IsSuccessStatusCode));
        Assert.All(all.Where(r => !r.IsSuccessStatusCode), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
        Assert.Equal(1, await CountAsync(s.TourScheduleId));
    }

    [Fact]
    public async Task Paid_online_leaves_no_balance_and_the_daily_report_adds_up()
    {
        var s = await fx.NewScheduleAsync(10);
        var (admin, site, key) = await ConnectAsync("PAID_ONLINE");
        await MapAsync(admin, site, "Volcán", s);
        await SendOneAsync(key, Json("P-1", "Volcán"));
        var id = (await BookingAsync(admin, site, "P-1")).ReservationId;
        var r = (await admin.GetFromJsonAsync<ReservationDto>($"/api/reservations/{id}"))!;
        Assert.Equal((0m, (decimal?)100m), (r.Payment.DueAtTour, r.Website!.PaidOnline));

        // Se suma una persona: solo se cobra lo que falta.
        var more = await PutAsync<ReservationDto>(admin, $"/api/reservations/{id}", new UpdateReservationRequest(s.TourScheduleId, Day,
            [.. r.Participants.Select(p => new ParticipantRequest(p.FirstName, p.LastName, p.Email, p.Phone, p.Notes)), new("Otra", "Persona", null, null, null)]));
        Assert.Equal(50m, more.Payment.DueAtTour);
        var row = (await admin.GetFromJsonAsync<PagedResult<ReservationSummary>>($"/api/reservations?from={Day:yyyy-MM-dd}&to={Day:yyyy-MM-dd}&pageSize=200"))!.Items.Single(x => x.ReservationId == id);
        Assert.Equal((50m, site.Name), (row.Balance, row.WebsiteName));

        var report = (await admin.GetFromJsonAsync<DailyOperationsDto>($"/api/reports/daily-operations?date={Day:yyyy-MM-dd}"))!;
        var line = report.Groups.SelectMany(g => g.Lines).Single(l => l.ReservationId == id);
        Assert.Equal("PAID_ONLINE", line.PaymentMode);
        Assert.Equal((150m, 100m, 50m, 150m), (line.Money.Total, line.Money.PaidOnline, line.Money.Balance, line.Money.Net));
        Assert.All(report.Totals, t => Assert.Equal(t.Money.Total, t.Money.CommissionCollected + t.Money.Balance + t.Money.OnCredit + t.Money.PaidOnline));
    }

    [Fact]
    public async Task Pickup_waits_for_the_operator_to_set_the_time()
    {
        var admin = await fx.ClientAsync("admin.a@test.local");
        var tour = await PostAsync<TourDto>(admin, "/api/tours", new TourRequest(null, "WP-" + Guid.NewGuid().ToString("N")[..6], "Con pick up", null, 180, null, null, OffersPickup: true));
        await PostAsync<TourDto>(admin, $"/api/tours/{tour.TourId}/status", new StatusRequest(Codes.Status.Active));
        var s = await PostAsync<ScheduleDto>(admin, $"/api/tours/{tour.TourId}/schedules", new ScheduleRequest("09:00", 20, 80m, "USD", EveryDay));
        var (_, site, key) = await ConnectAsync();
        await MapAsync(admin, site, "Kayak", s, fixedSchedule: false); // el único horario activo
        Assert.Equal("missing_pickup", (await SendOneAsync(key, Json("K-1", "Kayak"))).Issue);
        Assert.Equal("created", (await SendOneAsync(key, Json("K-2", "Kayak", hotel: "Hotel Sol"))).Result);
        var id = (await BookingAsync(admin, site, "K-2")).ReservationId;
        var r = (await admin.GetFromJsonAsync<ReservationDto>($"/api/reservations/{id}"))!;
        Assert.Equal((Codes.Reservation.Requested, "Hotel Sol", (string?)null), (r.Status, r.Pickup.Address, r.Pickup.Time));
        Assert.Equal(Codes.Reservation.Confirmed, (await PostAsync<ReservationDto>(admin, $"/api/reservations/{id}/confirm", new ConfirmRequest("08:00"))).Status);
    }

    [Fact]
    public async Task Partner_site_booking_uses_the_alliance_and_waits_for_confirmation()
    {
        var s = await fx.NewScheduleAsync(10);
        var (admin, site, key) = await ConnectAsync("COMMISSION_PREPAID", reservant: true);
        await MapAsync(admin, site, "Volcán", s);
        await SendOneAsync(key, Json("B-1", "Volcán"));
        var id = (await BookingAsync(admin, site, "B-1")).ReservationId;
        var r = (await admin.GetFromJsonAsync<ReservationDto>($"/api/reservations/{id}"))!;
        Assert.Equal((Codes.Reservation.Requested, (Guid?)fx.Data.AllianceAB, 90m), (r.Status, r.AllianceId, r.Payment.DueAtTour));
        // La operadora ve la reserva, pero no de qué web llegó.
        var op = await fx.ClientAsync("operator.a@test.local");
        Assert.Null((await op.GetFromJsonAsync<ReservationDto>($"/api/reservations/{id}"))!.Website);
    }

    [Fact]
    public async Task Website_price_is_used_also_in_another_currency()
    {
        var s = await fx.NewScheduleAsync(10);
        var (admin, site, key) = await ConnectAsync("PAID_ONLINE");
        await MapAsync(admin, site, "Volcán", s);
        await SendOneAsync(key, Json("V-1", "Volcán", total: "160.00"));
        await SendOneAsync(key, Json("V-2", "Volcán", total: 80000, currency: "CRC"));
        await SendOneAsync(key, Json("V-3", "Volcán"));
        async Task<ReservationDto> Get(string reference) =>
            (await admin.GetFromJsonAsync<ReservationDto>($"/api/reservations/{(await BookingAsync(admin, site, reference)).ReservationId}"))!;
        var (a, b, c) = (await Get("V-1"), await Get("V-2"), await Get("V-3"));
        Assert.Equal((80m, 160m, "USD", 0m, (decimal?)160m), (a.UnitPrice, a.TotalPrice, a.CurrencyCode, a.Payment.DueAtTour, a.Website!.PaidOnline));
        Assert.Contains("USD 80.00 por persona; el del tour era USD 50.00", a.History[0].Notes);
        Assert.Equal((40000m, "CRC"), (b.UnitPrice, b.CurrencyCode));
        Assert.Equal((50m, "USD"), (c.UnitPrice, c.CurrencyCode)); // sin precio: el del tour
        Assert.Equal("changed_on_site", (await SendOneAsync(key, Json("V-1", "Volcán", total: "170.00"))).Issue);
    }

    [Fact]
    public async Task Ambiguous_price_is_asked_once_and_then_waiting_bookings_are_created()
    {
        var s = await fx.NewScheduleAsync(10);
        var (admin, site, key) = await ConnectAsync();
        await MapAsync(admin, site, "Volcán", s);
        Assert.Equal("price_unclear", (await SendOneAsync(key, Json("Q-1", "Volcán", precio: 80))).Issue);
        Assert.Equal("price_unclear", (await SendOneAsync(key, Json("Q-2", "Volcán", precio: 80))).Issue);
        var one = await BookingAsync(admin, site, "Q-1");
        Assert.Equal((true, (decimal?)null), (one.SentPrice, one.UnitPrice));
        var byHand = await PostAsync<ReservationDto>(admin, $"/api/web-bookings/{one.WebsiteBookingId}/create",
            new CompleteWebBookingRequest(s.TourScheduleId, Day, 2, "Ana", "Mora", null, null, null, null, UnitPrice: 40m));
        Assert.Equal(80m, byHand.TotalPrice);
        await PutAsync<WebsiteDto>(admin, $"/api/websites/{site.WebsiteConnectionId}",
            new WebsiteRequest(site.Name, site.Url, site.BranchId, site.PaymentMode, FieldMap: new Dictionary<string, string> { ["unitPrice"] = "precio" }));
        var id = (await BookingAsync(admin, site, "Q-2")).ReservationId;
        Assert.Equal(160m, (await admin.GetFromJsonAsync<ReservationDto>($"/api/reservations/{id}"))!.TotalPrice);
    }

    [Fact]
    public async Task Partner_commission_uses_the_website_price_and_the_operator_is_told()
    {
        var s = await fx.NewScheduleAsync(10);
        var (admin, site, key) = await ConnectAsync("COMMISSION_PREPAID", reservant: true);
        await MapAsync(admin, site, "Volcán", s);
        await SendOneAsync(key, Json("G-1", "Volcán", total: 160));
        var id = (await BookingAsync(admin, site, "G-1")).ReservationId;
        var op = await fx.ClientAsync("operator.a@test.local");
        var r = (await op.GetFromJsonAsync<ReservationDto>($"/api/reservations/{id}"))!;
        Assert.Equal((160m, 16m, 144m), (r.TotalPrice, r.CommissionAmount, r.Payment.DueAtTour));
        Assert.Equal(new TourPriceDto(50m, "USD"), r.TourPrice);
        Assert.DoesNotContain(site.Name, r.History[0].Notes);
        // La alianza es solo en USD: con otra moneda no se inventa un cambio.
        Assert.Equal("review", (await SendOneAsync(key, Json("G-2", "Volcán", total: 80000, currency: "CRC"))).Result);
    }

    [Fact]
    public async Task Woocommerce_waits_for_payment_and_answers_its_test_message()
    {
        var s = await fx.NewScheduleAsync(10);
        var (admin, site, key) = await ConnectAsync("PAID_ONLINE");
        await MapAsync(admin, site, "Volcán", s);
        var (ping, none) = await SendAsync(key, "webhook_id=12", "application/x-www-form-urlencoded");
        Assert.Equal(HttpStatusCode.OK, ping);
        Assert.Empty(none);
        var date = Day.ToString("yyyy-MM-dd");
        Assert.Equal("ignored", (await SendOneAsync(key, Woo(501, "pending", date, ("Volcán", 2)))).Result);
        Assert.Equal("created", (await SendOneAsync(key, Woo(501, "processing", date, ("Volcán", 2)))).Result);
        Assert.Equal("duplicate", (await SendOneAsync(key, Woo(501, "completed", date, ("Volcán", 2)))).Result);
        Assert.Equal("cancelled_on_site", (await SendOneAsync(key, Woo(501, "refunded", date, ("Volcán", 2)))).Issue);
        Assert.Equal(1, await CountAsync(s.TourScheduleId));
    }

    [Fact]
    public async Task Address_stops_working_when_changed_paused_or_deleted()
    {
        var (admin, site, key) = await ConnectAsync();
        var url = $"/api/websites/{site.WebsiteConnectionId}";
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync("no-existe", "{}")).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(key, "hola", "text/plain")).Status);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, (await SendAsync(key, new string('x', 300_000))).Status);

        var second = (await PostAsync<WebsiteKeyDto>(admin, $"{url}/key", new { })).Key;
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(key, Json("Z", "x"))).Status);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(second, Json("Z", "x"))).Status);
        var request = new WebsiteRequest(site.Name, null, site.BranchId, site.PaymentMode, IsActive: false);
        await PutAsync<WebsiteDto>(admin, url, request);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(second, Json("Z", "x"))).Status);
        await PutAsync<WebsiteDto>(admin, url, request with { IsActive = true });
        (await admin.DeleteAsync(url)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(second, Json("Z", "x"))).Status);
        Assert.Equal("x", (await BookingAsync(admin, site, "Z")).Product); // lo recibido no se pierde
    }

    [Fact]
    public async Task Other_companies_and_roles_cannot_touch_a_site()
    {
        var (_, site, key) = await ConnectAsync();
        await SendOneAsync(key, Json("X-1", "x"));
        var adminA = await fx.ClientAsync("admin.a@test.local");
        var booking = await BookingAsync(adminA, site, "X-1");
        var adminB = await fx.ClientAsync("admin.b@test.local");
        var op = await fx.ClientAsync("operator.a@test.local");
        var url = $"/api/websites/{site.WebsiteConnectionId}";
        Assert.Equal(HttpStatusCode.Forbidden, (await adminB.GetAsync($"/api/companies/{site.CompanyId}/websites")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await adminB.GetAsync($"/api/companies/{site.CompanyId}/web-bookings")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await adminB.PostAsJsonAsync($"{url}/key", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await adminB.PostAsJsonAsync($"/api/web-bookings/{booking.WebsiteBookingId}/resolve", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await op.PostAsJsonAsync($"{url}/key", new { })).StatusCode);

        // Una operadora no puede usar formas de pago de reservante, ni la sucursal de otra empresa.
        foreach (var bad in new[] { new WebsiteRequest("W", null, fx.Data.BranchA1, "CREDIT"), new WebsiteRequest("W", null, fx.Data.BranchB1, "FULL_AT_TOUR"), new WebsiteRequest("W", "javascript:alert(1)", fx.Data.BranchA1, "FULL_AT_TOUR") })
            Assert.Equal(HttpStatusCode.BadRequest, (await adminA.PostAsJsonAsync($"/api/companies/{site.CompanyId}/websites", bad)).StatusCode);
    }
}
