using System.Net;
using System.Net.Http.Json;
using GestorReservas.Application.Alliances;
using GestorReservas.Application.Common;
using GestorReservas.Application.Companies;
using GestorReservas.Application.Reports;
using GestorReservas.Application.Reservations;
using GestorReservas.Application.Tours;
using GestorReservas.Application.Users;
using GestorReservas.Domain.Common;
using GestorReservas.Domain.Rules;
using static GestorReservas.Tests.DatabaseFixture;

namespace GestorReservas.Tests;

/// <summary>Reporte de operaciones del día. Cada prueba usa su propia operadora, así los totales no se mezclan con otras.</summary>
[Collection(DatabaseCollection.Name)]
public sealed class DailyOperationsTests(DatabaseFixture fx) : IAsyncLifetime
{
    private static readonly DateOnly Day = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(20);

    public Task InitializeAsync() { fx.Clock.Reset(); return Task.CompletedTask; }
    public Task DisposeAsync() { fx.Clock.Reset(); return Task.CompletedTask; }

    private sealed record Setup(Guid OperatorId, HttpClient Operator, HttpClient Agent, Guid UsdSchedule, Guid CrcSchedule);

    /// <summary>Operadora nueva aliada con la reservante B (10 %, con crédito, colones y dólares a 510), con un horario por moneda.</summary>
    private async Task<Setup> NewSetupAsync()
    {
        var code = "D" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var sa = await fx.ClientAsync(SuperAdminEmail);
        var company = await PostAsync<CompanyDto>(sa, "/api/companies", new CompanyRequest(code, code + " S.A.", code, Codes.CompanyType.Operator,
            null, null, null, "La Fortuna", "CR", "USD", "America/Costa_Rica"));
        var branch = await PostAsync<BranchDto>(sa, $"/api/companies/{company.CompanyId}/branches",
            new BranchRequest(code + "1", "Oficina", null, null, "La Fortuna", "CR", "America/Costa_Rica"));
        string admin = $"admin.{code.ToLower()}@test.local", op = $"op.{code.ToLower()}@test.local";
        await PostAsync<UserDto>(sa, "/api/users", new CreateUserRequest(company.CompanyId, null, Codes.Role.CompanyAdmin, "A", "B", admin, null, Password));
        await PostAsync<UserDto>(sa, "/api/users", new CreateUserRequest(company.CompanyId, branch.BranchId, Codes.Role.Operator, "A", "B", op, null, Password));

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var alliance = await PostAsync<AllianceDto>(await fx.ClientAsync(admin), "/api/alliances", new AllianceRequest(
            null, fx.Data.CompanyB, "PERCENTAGE", 10m, "CRC", today, today.AddDays(60), null, true, null, "WEEKLY", "EXCHANGE_RATE", "USD", 510m));
        await AcceptAsync(await fx.ClientAsync("admin.b@test.local"), alliance);

        var client = await fx.ClientAsync(op);
        var tour = await PostAsync<TourDto>(client, "/api/tours", new TourRequest(null, code, "Tour " + code, null, 120, null, null, OffersPickup: true));
        await PostAsync<TourDto>(client, $"/api/tours/{tour.TourId}/status", new StatusRequest(Codes.Status.Active));
        await PutAsync<TourDto>(client, $"/api/tours/{tour.TourId}/cancellation-policy", new CancellationPolicyDto(100, [new(0, 50)]));
        async Task<Guid> Schedule(string start, decimal price, string currency) => (await PostAsync<ScheduleDto>(client,
            $"/api/tours/{tour.TourId}/schedules", new ScheduleRequest(start, 50, price, currency, EveryDay))).TourScheduleId;
        return new Setup(company.CompanyId, client, await fx.ClientAsync("agent.b@test.local"),
            await Schedule("09:00", 100m, "USD"), await Schedule("13:00", 50000m, "CRC"));
    }

    private static async Task<Guid> BookAsync(Setup s, Guid schedule, int people, string mode, string? address, string? pickupTime)
    {
        var participants = Enumerable.Range(1, people)
            .Select(i => new ParticipantRequest("Persona", $"Numero {i}", null, i == 2 ? "8888-0000" : null, null)).ToList();
        var r = await PostAsync<ReservationDto>(s.Agent, "/api/reservations", new CreateReservationRequest(schedule, Day, null, participants, mode,
            new PickupRequest(address is null ? Codes.Pickup.OwnWay : Codes.Pickup.Custom, address, null)));
        if (pickupTime is not null || address is null)
            await PostAsync<ReservationDto>(s.Operator, $"/api/reservations/{r.ReservationId}/confirm", new ConfirmRequest(pickupTime));
        return r.ReservationId;
    }

    private static Task<DailyOperationsDto?> ReportAsync(HttpClient client, string extra = "") =>
        client.GetFromJsonAsync<DailyOperationsDto>($"/api/reports/daily-operations?date={Day:yyyy-MM-dd}{extra}");

    [Fact]
    public async Task Groups_by_pickup_and_splits_the_balance_between_cash_and_credit()
    {
        var s = await NewSetupAsync();
        await BookAsync(s, s.UsdSchedule, 1, "FULL_AT_TOUR", null, null);                         // cobra 100, debe 10 de comisión
        await BookAsync(s, s.UsdSchedule, 3, "CREDIT", "Hotel Sol", "07:30");                     // 270 a crédito
        await BookAsync(s, s.UsdSchedule, 2, "COMMISSION_PREPAID", "Hotel Arenal", "07:15");      // cobra 180
        await BookAsync(s, s.CrcSchedule, 2, "COMMISSION_PREPAID", " hotel  arenal", "07:15");    // cobra 90 000 colones
        await BookAsync(s, s.UsdSchedule, 4, "FULL_AT_TOUR", "Hotel Luna", null);                 // sin confirmar: fuera de los totales
        var cancelled = await BookAsync(s, s.UsdSchedule, 2, "CREDIT", "Hotel Sol", "07:30");
        await PostAsync<ReservationDto>(s.Agent, $"/api/reservations/{cancelled}/cancel", new ReasonRequest("No viaja")); // cargo 100: 90 a crédito

        var report = (await ReportAsync(s.Operator))!;

        Assert.Equal((4, 8, 1, 4), (report.Reservations, report.People, report.PendingReservations, report.PendingPeople));
        Assert.Equal([("PICKUP", "07:15", 4, 2), ("PICKUP", "07:30", 3, 1), ("OWN_WAY", null, 1, 1)],
            report.Groups.Select(g => (g.PickupType, g.Time, g.People, g.Lines.Count)));
        Assert.Equal("Hotel Arenal", report.Groups[0].Place);
        Assert.Equal(("Persona Numero 2", "8888-0000"), (report.Groups[0].Lines[0].ContactName, report.Groups[0].Lines[0].ContactPhone));
        Assert.Equal(cancelled, Assert.Single(report.CancelledWithCharge).ReservationId);

        Assert.Equal(["CRC", "USD"], report.Totals.Select(t => t.CurrencyCode));
        Assert.Equal(new OperationsMoney(100000, 10000, 90000, 0, 0), report.Totals[0].Money);
        var usd = report.Totals[1];
        Assert.Equal((3, 6), (usd.Reservations, usd.People));
        // Total 100 + 300 + 200 + 100 del cargo; la reservante se dejó 60, el cliente paga 280 y 360 quedan a crédito.
        Assert.Equal(new OperationsMoney(700, 60, 280, 360, 10), usd.Money);
        Assert.Equal(630, usd.Money.Net);
        Assert.Equal(["FULL_AT_TOUR", "COMMISSION_PREPAID", "CREDIT"], usd.ByMode.Select(m => m.PaymentMode));
        Assert.Equal(new OperationsMoney(400, 40, 0, 360, 0), usd.ByMode[2].Money);
    }

    [Fact]
    public async Task Uses_the_final_charge_once_the_reservation_ends()
    {
        var s = await NewSetupAsync();
        var id = await BookAsync(s, s.UsdSchedule, 2, "FULL_AT_TOUR", "Hotel Sol", "07:30");
        // La sesión se abre antes de mover el reloj: el token se firma con la hora del reloj de prueba.
        var op = await fx.ClientAsync(SuperAdminEmail);
        fx.Clock.Advance(OperationRules.StartUtc(Day, new TimeOnly(9, 0), "America/Costa_Rica").AddHours(1) - DateTime.UtcNow);
        await PostAsync<ReservationDto>(op, $"/api/reservations/{id}/no-show", new ReasonRequest("No llegó"));
        await PostAsync<ReservationDto>(op, $"/api/reservations/{id}/charge", new ChargeRequest(50, "Acuerdo", 0));

        var report = (await ReportAsync(op, $"&operatorCompanyId={s.OperatorId}"))!;
        Assert.Equal(Codes.Reservation.NoShow, report.Groups.Single().Lines.Single().Status);
        Assert.Equal(new OperationsMoney(50, 0, 50, 0, 0), report.Totals.Single().Money);
    }

    [Fact]
    public async Task Only_the_operator_sees_its_own_report()
    {
        var s = await NewSetupAsync();
        await BookAsync(s, s.UsdSchedule, 1, "FULL_AT_TOUR", null, null);
        var url = $"/api/reports/daily-operations?date={Day:yyyy-MM-dd}";

        Assert.Equal(HttpStatusCode.Forbidden, (await s.Agent.GetAsync(url)).StatusCode);
        // Otra operadora no puede pedir el reporte de esta: siempre recibe el suyo.
        var other = await fx.ClientAsync("operator.a@test.local");
        var report = (await ReportAsync(other, $"&operatorCompanyId={s.OperatorId}"))!;
        Assert.Equal(fx.Data.CompanyA, report.OperatorCompanyId);
        Assert.Equal(HttpStatusCode.BadRequest, (await (await fx.ClientAsync(SuperAdminEmail)).GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task Includes_direct_reservations_without_a_partner()
    {
        var s = await NewSetupAsync();
        await PostAsync<ReservationDto>(s.Operator, "/api/reservations", new CreateReservationRequest(s.UsdSchedule, Day, null,
            [new ParticipantRequest("Rosa", "Mata", null, "8888-1111", null)], null, new PickupRequest(Codes.Pickup.Custom, "Hotel Sol", null), "07:30"));
        await BookAsync(s, s.UsdSchedule, 2, "CREDIT", "Hotel Sol", "07:30");

        var report = (await ReportAsync(s.Operator))!;
        var group = Assert.Single(report.Groups);
        Assert.Equal((2, 3), (group.Lines.Count, group.People));
        var direct = group.Lines.Single(l => l.ReservantName is null);
        Assert.Equal(new OperationsMoney(100, 0, 100, 0, 0), direct.Money);
        Assert.Equal(new OperationsMoney(300, 20, 100, 180, 0), report.Totals.Single().Money);
    }
}
