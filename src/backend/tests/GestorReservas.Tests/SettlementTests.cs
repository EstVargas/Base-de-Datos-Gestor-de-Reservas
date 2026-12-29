using System.Net;
using System.Net.Http.Json;
using GestorReservas.Application.Alliances;
using GestorReservas.Application.Common;
using GestorReservas.Application.Companies;
using GestorReservas.Application.Reservations;
using GestorReservas.Application.Settlements;
using GestorReservas.Application.Tours;
using GestorReservas.Application.Users;
using GestorReservas.Domain.Common;
using GestorReservas.Domain.Rules;
using GestorReservas.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static GestorReservas.Tests.DatabaseFixture;

namespace GestorReservas.Tests;

/// <summary>
/// Modalidad de pago, crédito, política de cancelación y liquidaciones (decisión 2026-12-10).
/// Cada prueba crea su propia reservante, alianza y tour, así los saldos de una no se mezclan con otra.
/// </summary>
[Collection(DatabaseCollection.Name)]
public sealed class SettlementTests(DatabaseFixture fx) : IAsyncLifetime
{
    private static readonly DateOnly InTwoWeeks = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(14);

    public Task InitializeAsync() { fx.Clock.Reset(); return Task.CompletedTask; }
    public Task DisposeAsync() { fx.Clock.Reset(); return Task.CompletedTask; }

    private sealed record Setup(Guid AllianceId, Guid ReservantId, Guid TourId, Guid ScheduleId, string AgentEmail, string AdminEmail);

    /// <summary>Reservante nueva aliada con la operadora A (10 %), un tour nuevo de A con un horario de 100 USD.</summary>
    private async Task<Setup> NewSetupAsync(bool credit = false, decimal? creditLimit = null,
        string currency = "USD", string? currencyMode = null, string? secondary = null, decimal? rate = null,
        string commissionType = "PERCENTAGE", decimal commissionValue = 10m,
        decimal tourPrice = 100m, string tourCurrency = "USD")
    {
        var code = "R" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var sa = await fx.ClientAsync(SuperAdminEmail);
        var company = await PostAsync<CompanyDto>(sa, "/api/companies", new CompanyRequest(code, code + " S.A.", code, Codes.CompanyType.Reservant,
            null, code.ToLower() + "@test.local", null, "San José, Costa Rica", "CR", "USD", "America/Costa_Rica"));
        var branch = await PostAsync<BranchDto>(sa, $"/api/companies/{company.CompanyId}/branches",
            new BranchRequest(code + "1", "Sucursal", null, null, "Tamarindo, Guanacaste", "CR", "America/Costa_Rica"));
        var agent = $"agent.{code.ToLower()}@test.local";
        var admin = $"admin.{code.ToLower()}@test.local";
        await PostAsync<UserDto>(sa, "/api/users", new CreateUserRequest(company.CompanyId, branch.BranchId, Codes.Role.ReservantAgent, "A", "B", agent, null, Password));
        await PostAsync<UserDto>(sa, "/api/users", new CreateUserRequest(company.CompanyId, null, Codes.Role.CompanyAdmin, "A", "B", admin, null, Password));

        var adminA = await fx.ClientAsync("admin.a@test.local");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var alliance = await PostAsync<AllianceDto>(adminA, "/api/alliances", new AllianceRequest(
            null, company.CompanyId, commissionType, commissionValue, currency, today, today.AddDays(60), null, credit, creditLimit, "WEEKLY",
            currencyMode, secondary, rate));
        await AcceptAsync(await fx.ClientAsync(admin), alliance);

        var op = await fx.ClientAsync("operator.a@test.local");
        var tour = await PostAsync<TourDto>(op, "/api/tours", new TourRequest(null, code, "Tour " + code, null, 120, null, null));
        await PostAsync<TourDto>(op, $"/api/tours/{tour.TourId}/status", new StatusRequest(Codes.Status.Active));
        var schedule = await PostAsync<ScheduleDto>(op, $"/api/tours/{tour.TourId}/schedules",
            new ScheduleRequest("09:00", 50, tourPrice, tourCurrency, EveryDay));
        return new Setup(alliance.AllianceId, company.CompanyId, tour.TourId, schedule.TourScheduleId, agent, admin);
    }

    private static List<ParticipantRequest> People(int n) =>
        Enumerable.Range(1, n).Select(i => new ParticipantRequest("Persona", $"Numero {i}", null, null, null)).ToList();

    private async Task<HttpResponseMessage> BookAsync(Setup s, int people, string? mode) =>
        await (await fx.ClientAsync(s.AgentEmail)).PostAsJsonAsync("/api/reservations",
            new CreateReservationRequest(s.ScheduleId, InTwoWeeks, null, People(people), mode));

    private async Task<ReservationDto> BookOkAsync(Setup s, int people, string? mode)
    {
        var response = await BookAsync(s, people, mode);
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<ReservationDto>())!;
    }

    private static async Task AssertProblem(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == status, $"Expected {(int)status} {code}, got {(int)response.StatusCode}: {body}");
        Assert.Contains($"\"title\":\"{code}\"", body);
    }

    private static Task<ReservationDto> ActAsync(HttpClient client, Guid id, string action, object? body = null) =>
        PostAsync<ReservationDto>(client, $"/api/reservations/{id}/{action}", body ?? new { });

    [Fact]
    public async Task A_tour_specific_commission_replaces_the_alliance_commission()
    {
        var s = await NewSetupAsync();
        var adminA = await fx.ClientAsync("admin.a@test.local");
        var alliance = await PutAsync<AllianceDto>(adminA, $"/api/alliances/{s.AllianceId}/tour-commissions",
            new[] { new TourCommissionDto(s.TourId, null, "FIXED", 15m) });
        Assert.Single(alliance.TourCommissions);

        var agent = await fx.ClientAsync(s.AgentEmail);
        var terms = await agent.GetFromJsonAsync<BookingTermsDto>($"/api/reservations/terms?tourScheduleId={s.ScheduleId}&tourDate={InTwoWeeks:yyyy-MM-dd}");
        Assert.True(terms!.TourSpecificCommission);
        Assert.Equal(["FULL_AT_TOUR", "COMMISSION_PREPAID"], terms.AllowedPaymentModes);

        var r = await BookOkAsync(s, 2, "COMMISSION_PREPAID");
        Assert.Equal(("FIXED", 30m), (r.CommissionType, r.CommissionAmount));
        Assert.Equal(170, r.Payment.DueAtTour);
    }

    [Theory]
    [InlineData("FULL_AT_TOUR", 200)]
    [InlineData("COMMISSION_PREPAID", 180)]
    [InlineData("CREDIT", 0)]
    public async Task The_list_and_the_detail_show_the_same_balance_to_both_companies(string mode, int balance)
    {
        // 2 personas a 100 con 10 % de comisión: total 200, comisión 20.
        var s = await NewSetupAsync(credit: true);
        var r = await BookOkAsync(s, 2, mode);
        Assert.Equal((200m, 20m, (decimal)balance), (r.TotalPrice, r.CommissionAmount, r.Payment.DueAtTour));

        var agent = await fx.ClientAsync(s.AgentEmail);
        var url = $"/api/reservations?from={InTwoWeeks:yyyy-MM-dd}&to={InTwoWeeks:yyyy-MM-dd}&tourId={s.TourId}";
        foreach (var client in new[] { agent, await fx.ClientAsync("operator.a@test.local") })
        {
            var row = Assert.Single((await client.GetFromJsonAsync<PagedResult<ReservationSummary>>(url))!.Items);
            Assert.Equal((200m, (decimal)balance), (row.TotalPrice, row.Balance));
        }

        // Cancelada sin cargo: ya no queda balance por cobrar.
        var cancelled = await ActAsync(agent, r.ReservationId, "cancel", new ReasonRequest("No viaja"));
        Assert.Equal((0m, 0m), (cancelled.Payment.ChargedAmount!.Value, cancelled.Payment.DueAtTour));
        Assert.Equal(0, Assert.Single((await agent.GetFromJsonAsync<PagedResult<ReservationSummary>>(url))!.Items).Balance);
    }

    [Fact]
    public async Task Credit_needs_the_alliance_to_allow_it_and_stays_under_the_limit()
    {
        var noCredit = await NewSetupAsync();
        await AssertProblem(await BookAsync(noCredit, 1, "CREDIT"), HttpStatusCode.UnprocessableEntity, "payment_mode_not_allowed");

        // Límite 300: cada persona deja 90 pendientes (100 menos 10 de comisión).
        var s = await NewSetupAsync(credit: true, creditLimit: 300m);
        var first = await BookOkAsync(s, 3, "CREDIT");
        Assert.Equal(0, first.Payment.DueAtTour);
        await AssertProblem(await BookAsync(s, 1, "CREDIT"), HttpStatusCode.UnprocessableEntity, "credit_limit_exceeded");

        var agent = await fx.ClientAsync(s.AgentEmail);
        var terms = await agent.GetFromJsonAsync<BookingTermsDto>($"/api/reservations/terms?tourScheduleId={s.ScheduleId}&tourDate={InTwoWeeks:yyyy-MM-dd}");
        Assert.Equal((270m, 30m), (terms!.CreditUsed, terms.CreditAvailable!.Value));

        // Cancelar sin cargo libera el crédito.
        (await agent.PostAsJsonAsync($"/api/reservations/{first.ReservationId}/cancel", new ReasonRequest("No viaja"))).EnsureSuccessStatusCode();
        await BookOkAsync(s, 3, "CREDIT");
    }

    [Fact]
    public async Task Cancelling_charges_what_the_policy_copied_at_booking_says()
    {
        var s = await NewSetupAsync(credit: true);
        var op = await fx.ClientAsync("operator.a@test.local");
        await PutAsync<TourDto>(op, $"/api/tours/{s.TourId}/cancellation-policy",
            new CancellationPolicyDto(80, [new(48, 0), new(24, 50), new(0, 100)]));
        var r = await BookOkAsync(s, 2, "CREDIT");
        Assert.Equal(3, r.Payment.CancellationPolicy.Rules.Count);

        // Cambiar la política después no afecta la reserva ya hecha.
        await PutAsync<TourDto>(op, $"/api/tours/{s.TourId}/cancellation-policy", new CancellationPolicyDto(100, []));

        // Las sesiones se abren antes de mover el reloj: el token se firma con la hora del reloj de prueba.
        var agent = await fx.ClientAsync(s.AgentEmail);
        var adminA = await fx.ClientAsync("admin.a@test.local");
        op = await fx.ClientAsync("operator.a@test.local");
        var start = OperationRules.StartUtc(InTwoWeeks, new TimeOnly(9, 0), "America/Costa_Rica");
        fx.Clock.Advance(start.AddHours(-30) - DateTime.UtcNow);
        var cancelled = await PostAsync<ReservationDto>(agent, $"/api/reservations/{r.ReservationId}/cancel", new ReasonRequest("Cambio de planes"));
        Assert.Equal((50m, 100m), (cancelled.Payment.PenaltyPercent!.Value, cancelled.Payment.ChargedAmount!.Value));
        // A crédito, la reservante se quedó con el cargo y le debe a la operadora el cargo menos su comisión proporcional.
        Assert.Equal((10m, 90m), (cancelled.Payment.FinalCommission!.Value, cancelled.Payment.ReservantOwes!.Value));

        // La operadora puede corregir el cargo mientras no esté en una liquidación; la reservante no.
        var denied = await agent.PostAsJsonAsync($"/api/reservations/{r.ReservationId}/charge", new ChargeRequest(0, "x"));
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        var adjusted = await PostAsync<ReservationDto>(adminA, $"/api/reservations/{r.ReservationId}/charge", new ChargeRequest(60, "Acuerdo con el hotel"));
        Assert.Equal((60m, 54m), (adjusted.Payment.ChargedAmount!.Value, adjusted.Payment.ReservantOwes!.Value));

        // La comisión sobre el cargo es opcional: el administrador la puede quitar.
        var noCommission = await PostAsync<ReservationDto>(adminA, $"/api/reservations/{r.ReservationId}/charge", new ChargeRequest(60, "Sin comisión por cancelación", 0));
        Assert.Equal((0m, 60m, true), (noCommission.Payment.FinalCommission!.Value, noCommission.Payment.ReservantOwes!.Value, noCommission.Payment.CommissionOverridden));
        // El operador (no administrador) no puede corregir montos.
        Assert.Equal(HttpStatusCode.Forbidden, (await op.PostAsJsonAsync($"/api/reservations/{r.ReservationId}/charge", new ChargeRequest(0, "x"))).StatusCode);
    }

    [Fact]
    public async Task Both_companies_reconcile_and_settle_the_same_numbers()
    {
        var s = await NewSetupAsync(credit: true);
        var full = await BookOkAsync(s, 2, null);                   // 200 total, la operadora debe 20
        var prepaid = await BookOkAsync(s, 1, "COMMISSION_PREPAID"); // 100 total, nadie debe
        var credit = await BookOkAsync(s, 3, "CREDIT");             // 300 total, la reservante debe 270
        var op = await fx.ClientAsync("operator.a@test.local");
        var reservantAdmin = await fx.ClientAsync(s.AdminEmail);
        var adminA = await fx.ClientAsync("admin.a@test.local");
        var other = await fx.ClientAsync("agent.c@test.local");
        foreach (var r in new[] { full, prepaid, credit }) await ActAsync(op, r.ReservationId, "confirm");

        fx.Clock.Advance(TimeSpan.FromDays(15));
        foreach (var r in new[] { full, prepaid, credit }) await ActAsync(op, r.ReservationId, "complete");

        var from = InTwoWeeks.AddDays(-1);
        var to = InTwoWeeks.AddDays(1);
        var balanceUrl = $"/api/settlements/balances?from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}&allianceId={s.AllianceId}";
        var mine = (await reservantAdmin.GetFromJsonAsync<List<BalanceRowDto>>(balanceUrl))!.Single();
        var theirs = (await adminA.GetFromJsonAsync<List<BalanceRowDto>>(balanceUrl))!.Single();
        Assert.Equal(mine, theirs);
        Assert.Equal((3, 600m, 60m, 20m, 270m, 250m, 250m), (mine.ReservationCount, mine.TotalCharged, mine.TotalCommission,
            mine.OperatorOwes, mine.ReservantOwes, mine.Net, mine.PendingNet));

        // Otra reservante no ve nada de esta alianza.
        Assert.Equal(HttpStatusCode.Forbidden, (await other.GetAsync(balanceUrl)).StatusCode);

        // La operadora propone; no puede aceptar su propia propuesta.
        var proposed = await PostAsync<SettlementDto>(adminA, "/api/settlements", new CreateSettlementRequest(s.AllianceId, "USD", from, to, null));
        Assert.Equal(("PROPOSED", 3, 250m), (proposed.Status, proposed.ReservationCount, proposed.NetAmount));
        Assert.Equal(HttpStatusCode.Forbidden, (await adminA.PostAsJsonAsync($"/api/settlements/{proposed.SettlementId}/accept", new { })).StatusCode);
        // Una reserva en liquidación ya no se corrige.
        await AssertProblem(await adminA.PostAsJsonAsync($"/api/reservations/{credit.ReservationId}/charge", new ChargeRequest(1, "x")),
            HttpStatusCode.UnprocessableEntity, "in_settlement");
        // No se puede liquidar dos veces lo mismo.
        await AssertProblem(await adminA.PostAsJsonAsync("/api/settlements", new CreateSettlementRequest(s.AllianceId, "USD", from, to, null)),
            HttpStatusCode.UnprocessableEntity, "nothing_to_settle");

        // La reservante rechaza: las reservas vuelven a quedar pendientes y se propone otra.
        await PostAsync<SettlementDto>(reservantAdmin, $"/api/settlements/{proposed.SettlementId}/reject", new ReasonRequest("Falta una reserva"));
        var again = await PostAsync<SettlementDto>(adminA, "/api/settlements", new CreateSettlementRequest(s.AllianceId, "USD", from, to, null));
        Assert.Equal(3, again.Lines!.Count);

        var accepted = await PostAsync<SettlementDto>(reservantAdmin, $"/api/settlements/{again.SettlementId}/accept", new { });
        Assert.Equal("ACCEPTED", accepted.Status);
        // El neto es positivo: la reservante paga y la operadora confirma que lo recibió.
        Assert.Equal(HttpStatusCode.Forbidden,
            (await reservantAdmin.PostAsJsonAsync($"/api/settlements/{again.SettlementId}/paid", new SettlementPaidRequest("TRF-1"))).StatusCode);
        var paid = await PostAsync<SettlementDto>(adminA, $"/api/settlements/{again.SettlementId}/paid", new SettlementPaidRequest("TRF-1"));
        Assert.Equal(("PAID", "TRF-1"), (paid.Status, paid.PaymentReference));

        var after = (await adminA.GetFromJsonAsync<List<BalanceRowDto>>(balanceUrl))!.Single();
        Assert.Equal((0m, 250m), (after.PendingNet, after.PaidNet));
        var pendingLines = await adminA.GetFromJsonAsync<List<LedgerLineDto>>(
            $"/api/settlements/lines?from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}&allianceId={s.AllianceId}&state=pending");
        Assert.Empty(pendingLines!);
    }

    [Fact]
    public async Task A_fixed_currency_alliance_only_books_tours_in_its_currency()
    {
        var s = await NewSetupAsync(currency: "CRC");
        await AssertProblem(await BookAsync(s, 1, null), HttpStatusCode.UnprocessableEntity, "currency_not_allowed");
    }

    [Fact]
    public async Task An_exchange_rate_alliance_settles_everything_in_its_currency()
    {
        // Alianza en colones que también acepta dólares a 500. Comisión fija de 2 500 colones por persona = 5 USD.
        var s = await NewSetupAsync(credit: true, creditLimit: 100_000m, currency: "CRC", currencyMode: "EXCHANGE_RATE",
            secondary: "USD", rate: 500m, commissionType: "FIXED", commissionValue: 2500m);
        var r = await BookOkAsync(s, 2, "CREDIT");
        Assert.Equal(("USD", 10m), (r.CommissionCurrencyCode, r.CommissionAmount));

        var op = await fx.ClientAsync("operator.a@test.local");
        var adminA = await fx.ClientAsync("admin.a@test.local");
        var sa = await fx.ClientAsync(SuperAdminEmail);
        await ActAsync(op, r.ReservationId, "confirm");
        fx.Clock.Advance(TimeSpan.FromDays(15));
        await ActAsync(op, r.ReservationId, "complete");

        var balance = (await adminA.GetFromJsonAsync<List<BalanceRowDto>>(
            $"/api/settlements/balances?from={InTwoWeeks:yyyy-MM-dd}&to={InTwoWeeks:yyyy-MM-dd}&allianceId={s.AllianceId}"))!.Single();
        // A crédito: (200 - 10) USD x 500 = 95 000 colones.
        Assert.Equal(("CRC", 95_000m, 95_000m), (balance.CurrencyCode, balance.ReservantOwes, balance.CreditUsed!.Value));

        // Solo el Super Admin cambia la moneda o el tipo de cambio.
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var change = new AllianceRequest(null, s.ReservantId, "FIXED", 2500m, "CRC", today, today.AddDays(60), null, true, 100_000m, "WEEKLY",
            "EXCHANGE_RATE", "USD", 510m);
        Assert.Equal(HttpStatusCode.Forbidden, (await adminA.PutAsJsonAsync($"/api/alliances/{s.AllianceId}", change)).StatusCode);
        var updated = await PutAsync<AllianceDto>(sa, $"/api/alliances/{s.AllianceId}", change with { OperatorCompanyId = fx.Data.CompanyA });
        Assert.Equal(510m, updated.ExchangeRate);
    }

    [Theory]
    [InlineData("0.002", 40)]        // 20 000 colones x 0.002
    [InlineData("0.001961", 39.22)]  // con dos decimales quedaría en 0.00
    [InlineData("0.0196", 392)]      // con dos decimales quedaría en 0.02 y daría 400
    public async Task A_small_exchange_rate_keeps_its_six_decimals(string rateText, double owed)
    {
        // Alianza en dólares que también acepta un tour en colones, a 20 000 por persona.
        var rate = decimal.Parse(rateText, System.Globalization.CultureInfo.InvariantCulture);
        var s = await NewSetupAsync(credit: true, creditLimit: 100_000m, currency: "USD", currencyMode: "EXCHANGE_RATE",
            secondary: "CRC", rate: rate, commissionValue: 0m, tourPrice: 20_000m, tourCurrency: "CRC");
        var adminA = await fx.ClientAsync("admin.a@test.local");
        Assert.Equal(rate, (await adminA.GetFromJsonAsync<AllianceDto>($"/api/alliances/{s.AllianceId}"))!.ExchangeRate);

        var r = await BookOkAsync(s, 1, "CREDIT");
        await using var scope = fx.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(rate, await db.Reservations.IgnoreQueryFilters()
            .Where(x => x.ReservationId == r.ReservationId).Select(x => x.ExchangeRateSnapshot).SingleAsync());

        var op = await fx.ClientAsync("operator.a@test.local");
        await ActAsync(op, r.ReservationId, "confirm");
        fx.Clock.Advance(TimeSpan.FromDays(15));
        await ActAsync(op, r.ReservationId, "complete");
        var balance = (await adminA.GetFromJsonAsync<List<BalanceRowDto>>(
            $"/api/settlements/balances?from={InTwoWeeks:yyyy-MM-dd}&to={InTwoWeeks:yyyy-MM-dd}&allianceId={s.AllianceId}"))!.Single();
        Assert.Equal(("USD", (decimal)owed), (balance.CurrencyCode, balance.ReservantOwes));
    }

    [Fact]
    public async Task An_exchange_rate_with_more_than_six_decimals_is_rejected()
    {
        var adminA = await fx.ClientAsync("admin.a@test.local");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var response = await adminA.PostAsJsonAsync("/api/alliances", new AllianceRequest(null, fx.Data.CompanyB, "PERCENTAGE", 10m, "USD",
            today.AddDays(400), today.AddDays(430), null, CurrencyMode: "EXCHANGE_RATE", SecondaryCurrencyCode: "CRC", ExchangeRate: 0.0000004m));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("exchangeRate", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task A_settlement_can_only_include_tours_up_to_today()
    {
        var s = await NewSetupAsync();
        var adminA = await fx.ClientAsync("admin.a@test.local");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await AssertProblem(await adminA.PostAsJsonAsync("/api/settlements", new CreateSettlementRequest(s.AllianceId, "USD", today, today.AddDays(3), null)),
            HttpStatusCode.UnprocessableEntity, "period_not_closed");
    }
}
