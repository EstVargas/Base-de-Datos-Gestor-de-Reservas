using System.Net;
using System.Net.Http.Json;
using GestorReservas.Application.Admin;
using GestorReservas.Application.Common;
using GestorReservas.Application.Reports;
using GestorReservas.Application.Reservations;
using GestorReservas.Application.Settlements;
using GestorReservas.Application.Tours;
using GestorReservas.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static GestorReservas.Tests.DatabaseFixture;

namespace GestorReservas.Tests;

/// <summary>Bloque 11: la operadora crea reservas directas (walk-ins) o a nombre de una empresa aliada, con su contrato.</summary>
[Collection(DatabaseCollection.Name)]
public sealed class OperatorBookingTests(DatabaseFixture fx) : IAsyncLifetime
{
    private static readonly DateOnly InTwoWeeks = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(14);

    public Task InitializeAsync() { fx.Clock.Reset(); return Task.CompletedTask; }
    public Task DisposeAsync() { fx.Clock.Reset(); return Task.CompletedTask; }

    private static List<ParticipantRequest> People(int n) =>
        Enumerable.Range(1, n).Select(i => new ParticipantRequest("Persona", $"Numero {i}", null, null, null)).ToList();

    private static async Task AssertProblem(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == status, $"Expected {(int)status} {code}, got {(int)response.StatusCode}: {body}");
        Assert.Contains($"\"title\":\"{code}\"", body);
    }

    private Task<HttpClient> OperatorAsync() => fx.ClientAsync("operator.a@test.local");

    private async Task<ReservationDto> DirectAsync(Guid scheduleId, int people = 2) => await PostAsync<ReservationDto>(
        await OperatorAsync(), "/api/reservations", new CreateReservationRequest(scheduleId, InTwoWeeks, null, People(people)));

    private async Task<ScheduleDto> PickupScheduleAsync()
    {
        var op = await OperatorAsync();
        var tour = await PostAsync<TourDto>(op, "/api/tours",
            new TourRequest(null, "OB-" + Guid.NewGuid().ToString("N")[..6], "Con pick up", null, 180, null, null, OffersPickup: true));
        await PostAsync<TourDto>(op, $"/api/tours/{tour.TourId}/status", new StatusRequest(Codes.Status.Active));
        return await PostAsync<ScheduleDto>(op, $"/api/tours/{tour.TourId}/schedules", new ScheduleRequest("09:00", 20, 80m, "USD", EveryDay));
    }

    private async Task<List<string>> RecipientsAsync(Guid reservationId)
    {
        using var scope = fx.Factory.Services.CreateScope();
        return await fx.NewDbContext(scope).Notifications.IgnoreQueryFilters().Where(n => n.ReservationId == reservationId)
            .Select(n => n.NotificationTemplate!.EventType + ":" + n.Recipient).ToListAsync();
    }

    [Fact]
    public async Task Direct_reservation_is_confirmed_without_commission_and_holds_seats()
    {
        var s = await fx.NewScheduleAsync(capacity: 3);
        var r = await DirectAsync(s.TourScheduleId);
        Assert.Equal(Codes.Reservation.Confirmed, r.Status);
        Assert.Null(r.AllianceId);
        Assert.Null(r.ReservantName);
        Assert.Equal("OPERADORA-A", r.OperatorName);
        Assert.Equal(fx.Data.BranchA1, r.BranchId);
        Assert.Equal(0, r.CommissionAmount);
        Assert.Equal(100m, r.Payment.DueAtTour);
        Assert.True(r.CanManage);
        Assert.Empty(await RecipientsAsync(r.ReservationId));

        var full = await (await OperatorAsync()).PostAsJsonAsync("/api/reservations", new CreateReservationRequest(s.TourScheduleId, InTwoWeeks, null, People(2)));
        await AssertProblem(full, HttpStatusCode.Conflict, "no_availability");
    }

    [Fact]
    public async Task Direct_reservation_is_only_visible_to_the_operator()
    {
        var s = await fx.NewScheduleAsync(capacity: 10);
        var r = await DirectAsync(s.TourScheduleId);
        var url = $"/api/reservations/{r.ReservationId}";
        var list = $"/api/reservations?from={InTwoWeeks:yyyy-MM-dd}&to={InTwoWeeks:yyyy-MM-dd}&pageSize=200";

        foreach (var other in new[] { "agent.b@test.local", "agent.c@test.local" })
        {
            var client = await fx.ClientAsync(other);
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(url)).StatusCode);
            Assert.DoesNotContain((await client.GetFromJsonAsync<PagedResult<ReservationSummary>>(list))!.Items, x => x.ReservationId == r.ReservationId);
        }
        foreach (var own in new[] { "operator.a@test.local", "admin.a@test.local", SuperAdminEmail })
            Assert.Contains((await (await fx.ClientAsync(own)).GetFromJsonAsync<PagedResult<ReservationSummary>>(list))!.Items,
                x => x.ReservationId == r.ReservationId && x.ReservantName is null);
    }

    [Fact]
    public async Task Direct_reservation_only_takes_full_payment_and_its_terms_say_so()
    {
        var s = await fx.NewScheduleAsync(capacity: 10);
        var op = await OperatorAsync();
        var terms = (await op.GetFromJsonAsync<BookingTermsDto>($"/api/reservations/terms?tourScheduleId={s.TourScheduleId}&tourDate={InTwoWeeks:yyyy-MM-dd}"))!;
        Assert.Null(terms.AllianceId);
        Assert.Equal(0, terms.CommissionValue);
        Assert.Equal([Codes.PaymentMode.FullAtTour], terms.AllowedPaymentModes);
        var credit = await op.PostAsJsonAsync("/api/reservations",
            new CreateReservationRequest(s.TourScheduleId, InTwoWeeks, null, People(1), Codes.PaymentMode.Credit));
        await AssertProblem(credit, HttpStatusCode.UnprocessableEntity, "payment_mode_not_allowed");
    }

    [Fact]
    public async Task Operator_edits_a_direct_reservation_inside_48_hours_and_cancels_it()
    {
        var s = await fx.NewScheduleAsync(capacity: 10);
        var r = await DirectAsync(s.TourScheduleId);
        var op = await OperatorAsync();
        fx.Clock.Set(InTwoWeeks.ToDateTime(new TimeOnly(9, 0), DateTimeKind.Utc)); // 03:00 en Costa Rica, 6 horas antes
        var edited = await PutAsync<ReservationDto>(op, $"/api/reservations/{r.ReservationId}", new UpdateReservationRequest(s.TourScheduleId, InTwoWeeks, People(3)));
        Assert.Equal(3, edited.NumberOfParticipants);
        Assert.Equal(Codes.Reservation.Confirmed, edited.Status);

        var cancelled = await PostAsync<ReservationDto>(op, $"/api/reservations/{r.ReservationId}/cancel", new ReasonRequest("No puede venir"));
        Assert.Equal(Codes.Reservation.Cancelled, cancelled.Status);
        Assert.Empty(await RecipientsAsync(r.ReservationId));
    }

    [Fact]
    public async Task Direct_pickup_needs_the_time_and_an_address()
    {
        var s = await PickupScheduleAsync();
        var op = await OperatorAsync();
        Task<HttpResponseMessage> Book(PickupRequest p, string? time) => op.PostAsJsonAsync("/api/reservations",
            new CreateReservationRequest(s.TourScheduleId, InTwoWeeks, null, People(1), Pickup: p, PickupTime: time));

        await AssertProblem(await Book(new("BRANCH", null, null), "07:30"), HttpStatusCode.UnprocessableEntity, "pickup_branch_not_allowed");
        await AssertProblem(await Book(new("CUSTOM", "Hotel Sol", null), null), HttpStatusCode.BadRequest, "validation");
        var ok = await Book(new("CUSTOM", "Hotel Sol", null), "07:30");
        Assert.Equal(HttpStatusCode.Created, ok.StatusCode);
        var r = (await ok.Content.ReadFromJsonAsync<ReservationDto>())!;
        Assert.Equal("07:30", r.Pickup.Time);

        // Otro lugar: hay que volver a poner la hora.
        var moved = await PutAsync<ReservationDto>(op, $"/api/reservations/{r.ReservationId}",
            new UpdateReservationRequest(s.TourScheduleId, InTwoWeeks, People(1), Pickup: new("CUSTOM", "Hotel Luna", null)));
        Assert.Equal(Codes.Reservation.Requested, moved.Status);
        Assert.Null(moved.Pickup.Time);
    }

    [Fact]
    public async Task Direct_reservation_counts_for_the_operator_only_and_never_reaches_the_partner_accounts()
    {
        var s = await fx.NewScheduleAsync(capacity: 10);
        var sa = await fx.ClientAsync(SuperAdminEmail);
        async Task<int> Billed(Guid company) => (await sa.GetFromJsonAsync<List<BillingRowDto>>($"/api/billing?year={InTwoWeeks.Year}"))!
            .Where(x => x.CompanyId == company).Sum(x => x.ConfirmedReservations);
        var (a, b) = (await Billed(fx.Data.CompanyA), await Billed(fx.Data.CompanyB));
        var r = await DirectAsync(s.TourScheduleId);
        Assert.Equal(a + 1, await Billed(fx.Data.CompanyA));
        Assert.Equal(b, await Billed(fx.Data.CompanyB));

        var op = await OperatorAsync();
        var admin = await fx.ClientAsync("admin.a@test.local");
        fx.Clock.Set(InTwoWeeks.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        var done = await PostAsync<ReservationDto>(op, $"/api/reservations/{r.ReservationId}/complete", new { });
        Assert.Equal(100m, done.Payment.ChargedAmount);
        Assert.Equal(0m, done.Payment.OperatorOwes);
        (await admin.GetAsync("/api/settlements/balances")).EnsureSuccessStatusCode();
        Assert.DoesNotContain((await admin.GetFromJsonAsync<List<LedgerLineDto>>("/api/settlements/lines"))!, x => x.ReservationId == r.ReservationId);
        var charge = await admin.PostAsJsonAsync($"/api/reservations/{r.ReservationId}/charge", new ChargeRequest(80m, "Descuento", 5m));
        await AssertProblem(charge, HttpStatusCode.BadRequest, "validation");
        Assert.Equal(80m, (await PostAsync<ReservationDto>(admin, $"/api/reservations/{r.ReservationId}/charge", new ChargeRequest(80m, "Descuento"))).Payment.ChargedAmount);
    }

    [Fact]
    public async Task Operator_books_for_a_partner_with_its_contract()
    {
        var s = await fx.NewScheduleAsync(capacity: 10);
        var op = await OperatorAsync();
        var parties = (await op.GetFromJsonAsync<BookingPartiesDto>($"/api/reservations/booking-parties?tourDate={InTwoWeeks:yyyy-MM-dd}"))!;
        Assert.Contains(parties.OwnBranches, b => b.BranchId == fx.Data.BranchA1);
        var partner = Assert.Single(parties.Partners, p => p.CompanyId == fx.Data.CompanyB);
        Assert.Contains(partner.Branches, b => b.BranchId == fx.Data.BranchB1);
        Assert.DoesNotContain(parties.Partners, p => p.CompanyId == fx.Data.CompanyC);

        var r = await PostAsync<ReservationDto>(op, "/api/reservations", new CreateReservationRequest(s.TourScheduleId, InTwoWeeks, fx.Data.BranchB1, People(2)));
        Assert.Equal(Codes.Reservation.Confirmed, r.Status);
        Assert.Equal(fx.Data.AllianceAB, r.AllianceId);
        Assert.Equal("RESERVANTE-B", r.ReservantName);
        Assert.Equal(10m, r.CommissionAmount); // 10 % de 100
        Assert.False(r.CanManage);
        Assert.Equal(["RESERVATION_CONFIRMED:b1@test.local"], await RecipientsAsync(r.ReservationId));

        // Desde ahí es de la reservante: ella la ve y la cancela, la operadora no.
        var cancel = await op.PostAsJsonAsync($"/api/reservations/{r.ReservationId}/cancel", new ReasonRequest("x"));
        Assert.Equal(HttpStatusCode.Forbidden, cancel.StatusCode);
        var agent = await fx.ClientAsync("agent.b@test.local");
        Assert.True((await agent.GetFromJsonAsync<ReservationDto>($"/api/reservations/{r.ReservationId}"))!.CanManage);
        await PostAsync<ReservationDto>(agent, $"/api/reservations/{r.ReservationId}/cancel", new ReasonRequest("Cliente no viaja"));
    }

    [Fact]
    public async Task Customers_are_emailed_and_partner_emails_never_go_out_for_direct_reservations()
    {
        var s = await fx.NewScheduleAsync(capacity: 20);
        var op = await OperatorAsync();
        var admin = await fx.ClientAsync("admin.a@test.local"); // antes de mover el reloj
        List<ParticipantRequest> With(int n) => [new("Ana", "Mora", "ana@cliente.test", null, null), .. People(n - 1)];
        Task<ReservationDto> Book(Guid? branch) => PostAsync<ReservationDto>(op, "/api/reservations",
            new CreateReservationRequest(s.TourScheduleId, InTwoWeeks, branch, With(2)));
        const string confirmed = "RESERVATION_CONFIRMED_CUSTOMER:ana@cliente.test", cancelled = "RESERVATION_CANCELLED_CUSTOMER:ana@cliente.test";

        // Directa: al cambiar algo que el cliente debe saber se le confirma otra vez; un cambio de nombre no avisa.
        var direct = await Book(null);
        Assert.Equal([confirmed], await RecipientsAsync(direct.ReservationId));
        var url = $"/api/reservations/{direct.ReservationId}";
        await PutAsync<ReservationDto>(op, url, new UpdateReservationRequest(s.TourScheduleId, InTwoWeeks, With(2)));
        Assert.Equal([confirmed], await RecipientsAsync(direct.ReservationId));
        await PutAsync<ReservationDto>(op, url, new UpdateReservationRequest(s.TourScheduleId, InTwoWeeks, With(3)));
        await PostAsync<ReservationDto>(op, $"{url}/cancel", new ReasonRequest("No puede venir"));
        Assert.Equal([cancelled, confirmed, confirmed], (await RecipientsAsync(direct.ReservationId)).Order());

        // Para una aliada: también se avisa a la reservante.
        var partner = await Book(fx.Data.BranchB1);
        Assert.Equal(["RESERVATION_CONFIRMED:b1@test.local", confirmed], (await RecipientsAsync(partner.ReservationId)).Order(StringComparer.Ordinal));

        var missed = await Book(null);
        fx.Clock.Set(InTwoWeeks.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        await PostAsync<ReservationDto>(op, $"/api/reservations/{missed.ReservationId}/no-show", new ReasonRequest("No llegó"));
        Assert.Equal([confirmed, "RESERVATION_NO_SHOW_CUSTOMER:ana@cliente.test"], (await RecipientsAsync(missed.ReservationId)).Order());

        // El reporte del día la muestra sin reservante, y con comisión 0.
        var report = (await admin.GetFromJsonAsync<DailyOperationsDto>($"/api/reports/daily-operations?date={InTwoWeeks:yyyy-MM-dd}"))!;
        var line = report.Groups.SelectMany(g => g.Lines).Single(l => l.ReservationId == missed.ReservationId);
        Assert.Null(line.ReservantName);
        Assert.Equal((0m, 0m), (line.Money.CommissionOwed, line.Money.OnCredit));
        Assert.Equal(line.Money.Total, line.Money.Balance);
    }

    [Fact]
    public async Task Nobody_books_for_a_company_without_a_contract_or_for_another_company()
    {
        var s = await fx.NewScheduleAsync(capacity: 10);
        var noAlliance = await (await OperatorAsync()).PostAsJsonAsync("/api/reservations",
            new CreateReservationRequest(s.TourScheduleId, InTwoWeeks, fx.Data.BranchC1, People(1)));
        await AssertProblem(noAlliance, HttpStatusCode.UnprocessableEntity, "no_active_alliance");

        // Un agente no puede reservar como si fuera la operadora ni a nombre de otra reservante.
        var agent = await fx.ClientAsync("agent.b@test.local");
        foreach (var branch in new[] { fx.Data.BranchA1, fx.Data.BranchC1 })
            Assert.Equal(HttpStatusCode.Forbidden, (await agent.PostAsJsonAsync("/api/reservations",
                new CreateReservationRequest(s.TourScheduleId, InTwoWeeks, branch, People(1)))).StatusCode);
    }
}
