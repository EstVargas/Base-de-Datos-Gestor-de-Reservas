using System.Net;
using System.Net.Http.Json;
using GestorReservas.Application.Alliances;
using GestorReservas.Application.Auth;
using GestorReservas.Application.Common;
using GestorReservas.Application.Reservations;
using GestorReservas.Application.Tours;
using GestorReservas.Application.Users;
using GestorReservas.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static GestorReservas.Tests.DatabaseFixture;

namespace GestorReservas.Tests;

/// <summary>Una prueba por regla de la sección "Business logic reference" del plan.</summary>
[Collection(DatabaseCollection.Name)]
public sealed class ReservationTests(DatabaseFixture fx) : IAsyncLifetime
{
    private static readonly DateOnly InTwoWeeks = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(14);

    public Task InitializeAsync() { fx.Clock.Reset(); return Task.CompletedTask; }
    public Task DisposeAsync() { fx.Clock.Reset(); return Task.CompletedTask; }

    private static List<ParticipantRequest> People(int n) =>
        Enumerable.Range(1, n).Select(i => new ParticipantRequest("Persona", $"Numero {i}", null, null, null)).ToList();

    private async Task<HttpResponseMessage> BookAsync(HttpClient client, Guid scheduleId, DateOnly date, int people, Guid? branchId = null) =>
        await client.PostAsJsonAsync("/api/reservations", new CreateReservationRequest(scheduleId, date, branchId, People(people)));

    private async Task<ReservationDto> BookOkAsync(Guid scheduleId, DateOnly date, int people)
    {
        var response = await BookAsync(await fx.ClientAsync("agent.b@test.local"), scheduleId, date, people);
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<ReservationDto>())!;
    }

    private static async Task AssertProblem(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == status, $"Expected {(int)status} {code}, got {(int)response.StatusCode}: {body}");
        Assert.Contains($"\"title\":\"{code}\"", body);
    }

    private async Task<AvailabilityDto> AvailabilityAsync(Guid scheduleId, DateOnly date)
    {
        var agent = await fx.ClientAsync("agent.b@test.local");
        var list = await agent.GetFromJsonAsync<List<AvailabilityDto>>($"/api/tours/{fx.Data.TourId}/availability?from={date:yyyy-MM-dd}&to={date:yyyy-MM-dd}");
        return list!.Single(a => a.TourScheduleId == scheduleId);
    }

    [Fact]
    public async Task Availability_is_capacity_minus_held_seats_and_cancel_frees_them()
    {
        var s = await fx.NewScheduleAsync(capacity: 10);
        var r = await BookOkAsync(s.TourScheduleId, InTwoWeeks, 4);
        Assert.Equal(6, (await AvailabilityAsync(s.TourScheduleId, InTwoWeeks)).Available);

        var agent = await fx.ClientAsync("agent.b@test.local");
        (await agent.PostAsJsonAsync($"/api/reservations/{r.ReservationId}/cancel", new ReasonRequest("Cliente no viaja"))).EnsureSuccessStatusCode();
        var after = await AvailabilityAsync(s.TourScheduleId, InTwoWeeks);
        Assert.Equal(10, after.Available);
        Assert.True(after.Bookable);
    }

    [Fact]
    public async Task Booking_more_than_the_free_seats_is_refused()
    {
        var s = await fx.NewScheduleAsync(capacity: 3);
        await BookOkAsync(s.TourScheduleId, InTwoWeeks, 2);
        var response = await BookAsync(await fx.ClientAsync("agent.b@test.local"), s.TourScheduleId, InTwoWeeks, 2);
        await AssertProblem(response, HttpStatusCode.Conflict, "no_availability");
        Assert.Equal(1, (await AvailabilityAsync(s.TourScheduleId, InTwoWeeks)).Available);
    }

    [Fact]
    public async Task The_last_seats_are_never_sold_twice_under_concurrent_bookings()
    {
        var s = await fx.NewScheduleAsync(capacity: 5);
        var clients = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => fx.ClientAsync("agent.b@test.local")));

        var responses = await Task.WhenAll(clients.Select(c => BookAsync(c, s.TourScheduleId, InTwoWeeks, 1)));

        Assert.Equal(5, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(7, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        var a = await AvailabilityAsync(s.TourScheduleId, InTwoWeeks);
        Assert.Equal(5, a.Held);
        Assert.Equal(0, a.Available);
        Assert.Equal("full", a.Reason);
    }

    [Fact]
    public async Task A_schedule_only_takes_bookings_on_its_days_and_not_on_exception_dates()
    {
        var monday = InTwoWeeks.AddDays(((int)DayOfWeek.Monday - (int)InTwoWeeks.DayOfWeek + 7) % 7);
        var s = await fx.NewScheduleAsync(capacity: 10, days: new ScheduleDays(true, false, false, false, false, false, false));
        var agent = await fx.ClientAsync("agent.b@test.local");

        await AssertProblem(await BookAsync(agent, s.TourScheduleId, monday.AddDays(1), 1), (HttpStatusCode)422, "not_operating");

        var op = await fx.ClientAsync("operator.a@test.local");
        (await op.PostAsJsonAsync($"/api/schedules/{s.TourScheduleId}/exceptions", new CalendarExceptionRequest(monday, "HOLIDAY", "Feriado"))).EnsureSuccessStatusCode();
        await AssertProblem(await BookAsync(agent, s.TourScheduleId, monday, 1), (HttpStatusCode)422, "not_operating");
        Assert.Equal("calendar_holiday", (await AvailabilityAsync(s.TourScheduleId, monday)).Reason);
    }

    [Fact]
    public async Task A_blocked_schedule_takes_no_bookings()
    {
        var s = await fx.NewScheduleAsync(capacity: 10);
        var op = await fx.ClientAsync("operator.a@test.local");
        (await op.PostAsJsonAsync($"/api/schedules/{s.TourScheduleId}/status", new StatusRequest("BLOCKED"))).EnsureSuccessStatusCode();
        await AssertProblem(await BookAsync(await fx.ClientAsync("agent.b@test.local"), s.TourScheduleId, InTwoWeeks, 1), (HttpStatusCode)422, "schedule_not_active");
    }

    [Fact]
    public async Task Booking_needs_an_active_alliance_that_covers_the_date()
    {
        var s = await fx.NewScheduleAsync(capacity: 10);
        var agentB = await fx.ClientAsync("agent.b@test.local");

        // Fuera de la vigencia (la alianza dura 60 días).
        var late = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(90);
        await AssertProblem(await BookAsync(agentB, s.TourScheduleId, late, 1), (HttpStatusCode)422, "no_active_alliance");

        // Alianza suspendida.
        var adminA = await fx.ClientAsync("admin.a@test.local");
        (await adminA.PostAsJsonAsync($"/api/alliances/{fx.Data.AllianceAB}/status", new StatusRequest("SUSPENDED"))).EnsureSuccessStatusCode();
        try
        {
            await AssertProblem(await BookAsync(agentB, s.TourScheduleId, InTwoWeeks, 1), (HttpStatusCode)422, "no_active_alliance");
        }
        finally
        {
            (await adminA.PostAsJsonAsync($"/api/alliances/{fx.Data.AllianceAB}/status", new StatusRequest("ACTIVE"))).EnsureSuccessStatusCode();
        }

        // Una reservante sin alianza ni siquiera ve el tour.
        var agentC = await fx.ClientAsync("agent.c@test.local");
        Assert.Equal(HttpStatusCode.NotFound, (await BookAsync(agentC, s.TourScheduleId, InTwoWeeks, 1)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await agentC.GetAsync($"/api/tours/{fx.Data.TourId}")).StatusCode);
    }

    [Fact]
    public async Task The_booking_branch_must_belong_to_the_agents_company()
    {
        var s = await fx.NewScheduleAsync(capacity: 10);
        var response = await BookAsync(await fx.ClientAsync("agent.b@test.local"), s.TourScheduleId, InTwoWeeks, 1, fx.Data.BranchC1);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task A_reservation_needs_at_least_one_participant_and_the_count_matches()
    {
        var s = await fx.NewScheduleAsync(capacity: 10);
        await AssertProblem(await BookAsync(await fx.ClientAsync("agent.b@test.local"), s.TourScheduleId, InTwoWeeks, 0), HttpStatusCode.BadRequest, "validation");

        var r = await BookOkAsync(s.TourScheduleId, InTwoWeeks, 3);
        Assert.Equal(3, r.NumberOfParticipants);
        Assert.Equal(3, r.Participants.Count);
    }

    [Fact]
    public async Task Price_and_commission_are_frozen_when_booked()
    {
        var s = await fx.NewScheduleAsync(capacity: 10, price: 50m);
        var r = await BookOkAsync(s.TourScheduleId, InTwoWeeks, 2);
        Assert.Equal(50m, r.UnitPrice);
        Assert.Equal(100m, r.TotalPrice);
        Assert.Equal("PERCENTAGE", r.CommissionType);
        Assert.Equal(10m, r.CommissionAmount); // 10 % de 100

        var op = await fx.ClientAsync("operator.a@test.local");
        await PutAsync<ScheduleDto>(op, $"/api/schedules/{s.TourScheduleId}",
            new ScheduleRequest("09:00", 10, 80m, "USD", EveryDay, "Temporada alta"));

        var agent = await fx.ClientAsync("agent.b@test.local");
        var again = await agent.GetFromJsonAsync<ReservationDto>($"/api/reservations/{r.ReservationId}");
        Assert.Equal(50m, again!.UnitPrice);
        var history = await op.GetFromJsonAsync<List<PriceHistoryDto>>($"/api/schedules/{s.TourScheduleId}/price-history");
        Assert.Equal(2, history!.Count);
        Assert.Equal(50m, history[0].PreviousPrice);
        Assert.Equal(80m, history[0].NewPrice);
    }

    [Fact]
    public async Task Changes_are_refused_within_48_hours_of_the_start()
    {
        var s = await fx.NewScheduleAsync(capacity: 10);
        var r = await BookOkAsync(s.TourScheduleId, InTwoWeeks, 2);
        var agent = await fx.ClientAsync("agent.b@test.local");
        var change = new UpdateReservationRequest(s.TourScheduleId, InTwoWeeks, People(3));

        (await agent.PutAsJsonAsync($"/api/reservations/{r.ReservationId}", change)).EnsureSuccessStatusCode();

        // 13 días después, faltan menos de 48 horas.
        fx.Clock.Advance(TimeSpan.FromDays(13));
        var late = await agent.PutAsJsonAsync($"/api/reservations/{r.ReservationId}", change);
        await AssertProblem(late, (HttpStatusCode)422, "modification_window_closed");
    }

    [Fact]
    public async Task Status_changes_follow_the_matrix_and_are_recorded()
    {
        var s = await fx.NewScheduleAsync(capacity: 10);
        var r = await BookOkAsync(s.TourScheduleId, InTwoWeeks, 2);
        var agent = await fx.ClientAsync("agent.b@test.local");
        var op = await fx.ClientAsync("operator.a@test.local");

        // El agente no tiene permiso para confirmar.
        Assert.Equal(HttpStatusCode.Forbidden, (await agent.PostAsync($"/api/reservations/{r.ReservationId}/confirm", null)).StatusCode);

        var confirmed = await PostAsync<ReservationDto>(op, $"/api/reservations/{r.ReservationId}/confirm", new { });
        Assert.Equal("CONFIRMED", confirmed.Status);
        Assert.NotNull(confirmed.ConfirmationDate);

        await AssertProblem(await op.PostAsync($"/api/reservations/{r.ReservationId}/confirm", null), (HttpStatusCode)422, "invalid_transition");
        await AssertProblem(await op.PostAsync($"/api/reservations/{r.ReservationId}/complete", null), (HttpStatusCode)422, "not_started");

        fx.Clock.Advance(TimeSpan.FromDays(15));
        var completed = await PostAsync<ReservationDto>(op, $"/api/reservations/{r.ReservationId}/complete", new { });
        Assert.Equal("COMPLETED", completed.Status);
        Assert.Equal(["REQUESTED", "CONFIRMED", "COMPLETED"], completed.History.Select(h => h.NewStatus));

        await AssertProblem(await agent.PostAsJsonAsync($"/api/reservations/{r.ReservationId}/cancel", new ReasonRequest("x")),
            (HttpStatusCode)422, "invalid_transition");
    }

    [Fact]
    public async Task Operator_admin_confirms_and_rejects_but_reservant_admin_cannot()
    {
        var s = await fx.NewScheduleAsync(capacity: 10);
        var first = await BookOkAsync(s.TourScheduleId, InTwoWeeks, 2);
        var second = await BookOkAsync(s.TourScheduleId, InTwoWeeks, 2);

        // El mismo rol en la empresa reservante no puede confirmar ni rechazar.
        var adminB = await fx.ClientAsync("admin.b@test.local");
        await AssertProblem(await adminB.PostAsync($"/api/reservations/{first.ReservationId}/confirm", null), HttpStatusCode.Forbidden, "forbidden");
        await AssertProblem(await adminB.PostAsJsonAsync($"/api/reservations/{first.ReservationId}/reject", new ReasonRequest("x")), HttpStatusCode.Forbidden, "forbidden");

        var adminA = await fx.ClientAsync("admin.a@test.local");
        Assert.Equal("CONFIRMED", (await PostAsync<ReservationDto>(adminA, $"/api/reservations/{first.ReservationId}/confirm", new { })).Status);
        Assert.Equal("REJECTED", (await PostAsync<ReservationDto>(adminA, $"/api/reservations/{second.ReservationId}/reject", new ReasonRequest("Sin guía"))).Status);
    }

    [Fact]
    public async Task Rejecting_needs_a_reason_and_frees_the_seats()
    {
        var s = await fx.NewScheduleAsync(capacity: 2);
        var r = await BookOkAsync(s.TourScheduleId, InTwoWeeks, 2);
        var op = await fx.ClientAsync("operator.a@test.local");
        await AssertProblem(await op.PostAsJsonAsync($"/api/reservations/{r.ReservationId}/reject", new ReasonRequest("")), HttpStatusCode.BadRequest, "validation");

        var rejected = await PostAsync<ReservationDto>(op, $"/api/reservations/{r.ReservationId}/reject", new ReasonRequest("Sin guía disponible"));
        Assert.Equal("REJECTED", rejected.Status);
        Assert.Equal(2, (await AvailabilityAsync(s.TourScheduleId, InTwoWeeks)).Available);
    }

    [Fact]
    public async Task Changing_a_confirmed_reservation_sends_it_back_for_confirmation()
    {
        var s = await fx.NewScheduleAsync(capacity: 10);
        var r = await BookOkAsync(s.TourScheduleId, InTwoWeeks, 2);
        var op = await fx.ClientAsync("operator.a@test.local");
        await PostAsync<ReservationDto>(op, $"/api/reservations/{r.ReservationId}/confirm", new { });

        var agent = await fx.ClientAsync("agent.b@test.local");
        var changed = await PutAsync<ReservationDto>(agent, $"/api/reservations/{r.ReservationId}",
            new UpdateReservationRequest(s.TourScheduleId, InTwoWeeks.AddDays(1), People(2)));
        Assert.Equal("REQUESTED", changed.Status);
        Assert.Equal(InTwoWeeks.AddDays(1), changed.TourDate);
        Assert.Equal(10, (await AvailabilityAsync(s.TourScheduleId, InTwoWeeks)).Available);
    }

    [Fact]
    public async Task Both_companies_see_the_reservation_and_outsiders_do_not()
    {
        var s = await fx.NewScheduleAsync(capacity: 10);
        var r = await BookOkAsync(s.TourScheduleId, InTwoWeeks, 1);

        var op = await fx.ClientAsync("operator.a@test.local");
        var seen = await op.GetFromJsonAsync<ReservationDto>($"/api/reservations/{r.ReservationId}");
        Assert.Equal("Sucursal B1", seen!.BranchName);

        var agentC = await fx.ClientAsync("agent.c@test.local");
        Assert.Equal(HttpStatusCode.NotFound, (await agentC.GetAsync($"/api/reservations/{r.ReservationId}")).StatusCode);
    }

    [Fact]
    public async Task Booking_queues_a_notification_and_writes_the_audit_log()
    {
        var s = await fx.NewScheduleAsync(capacity: 10);
        var agent = await fx.ClientAsync("agent.b@test.local");
        var correlation = Guid.NewGuid();
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/reservations")
        {
            Content = JsonContent.Create(new CreateReservationRequest(s.TourScheduleId, InTwoWeeks, null, People(1))),
        };
        request.Headers.Add("X-Correlation-Id", correlation.ToString());
        var response = await agent.SendAsync(request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var r = (await response.Content.ReadFromJsonAsync<ReservationDto>())!;

        using var scope = fx.Factory.Services.CreateScope();
        var db = fx.NewDbContext(scope);
        var notification = await db.Notifications.IgnoreQueryFilters().SingleAsync(n => n.ReservationId == r.ReservationId);
        Assert.Equal("operadora-a@test.local", notification.Recipient);
        Assert.Equal("PENDING", notification.Status);

        var log = await db.AuditLogs.IgnoreQueryFilters()
            .Where(l => l.EntityName == "Reservation" && l.RecordId == r.ReservationId.ToString()).SingleAsync();
        Assert.Equal(correlation, log.CorrelationId);
        Assert.Equal(fx.Data.CompanyB, log.CompanyId);
    }

    [Fact]
    public async Task Capacity_can_not_drop_below_seats_already_reserved()
    {
        var s = await fx.NewScheduleAsync(capacity: 10);
        await BookOkAsync(s.TourScheduleId, InTwoWeeks, 6);
        var op = await fx.ClientAsync("operator.a@test.local");
        var response = await op.PutAsJsonAsync($"/api/schedules/{s.TourScheduleId}", new ScheduleRequest("09:00", 5, 50m, "USD", EveryDay));
        await AssertProblem(response, HttpStatusCode.Conflict, "capacity_below_reserved");
    }

    [Fact]
    public async Task Reservants_can_see_but_not_edit_the_operators_tours()
    {
        var agent = await fx.ClientAsync("agent.b@test.local");
        var tour = await agent.GetFromJsonAsync<TourDto>($"/api/tours/{fx.Data.TourId}");
        Assert.Equal("OPERADORA-A", tour!.OperatorName);

        var adminB = await fx.ClientAsync("admin.b@test.local");
        var edit = await adminB.PostAsJsonAsync($"/api/tours/{fx.Data.TourId}/schedules", new ScheduleRequest("10:00", 5, 1m, "USD", EveryDay));
        Assert.Equal(HttpStatusCode.Forbidden, edit.StatusCode);
    }

    [Fact]
    public async Task Company_admins_book_by_picking_one_of_their_branches()
    {
        var s = await fx.NewScheduleAsync(capacity: 10);
        var adminB = await fx.ClientAsync("admin.b@test.local");
        await AssertProblem(await BookAsync(adminB, s.TourScheduleId, InTwoWeeks, 1), HttpStatusCode.BadRequest, "validation");
        var created = await BookAsync(adminB, s.TourScheduleId, InTwoWeeks, 2, fx.Data.BranchB1);
        Assert.True(created.StatusCode == HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        var r = (await created.Content.ReadFromJsonAsync<ReservationDto>())!;
        (await adminB.PostAsJsonAsync($"/api/reservations/{r.ReservationId}/cancel", new ReasonRequest("Prueba"))).EnsureSuccessStatusCode();

        var adminA = await fx.ClientAsync("admin.a@test.local");
        await AssertProblem(await BookAsync(adminA, s.TourScheduleId, InTwoWeeks, 1), HttpStatusCode.BadRequest, "validation");
        var direct = await BookAsync(adminA, s.TourScheduleId, InTwoWeeks, 1, fx.Data.BranchA1); // directa de la operadora
        Assert.Null((await direct.Content.ReadFromJsonAsync<ReservationDto>())!.AllianceId);

        var me = await adminB.GetFromJsonAsync<UserProfile>("/api/me");
        Assert.Equal("RESERVANT", me!.CompanyType);
    }

    [Fact]
    public async Task Alliances_follow_the_company_type_rules()
    {
        var adminA = await fx.ClientAsync("admin.a@test.local");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await AssertProblem(await adminA.PostAsJsonAsync("/api/alliances",
            new AllianceRequest(null, fx.Data.CompanyA, "FIXED", 5, "USD", today, today.AddDays(5), null)), (HttpStatusCode)422, "wrong_company_type");
        await AssertProblem(await adminA.PostAsJsonAsync("/api/alliances",
            new AllianceRequest(null, fx.Data.CompanyB, "PERCENTAGE", 10, "USD", today, today.AddDays(5), null)), HttpStatusCode.Conflict, "alliance_overlap");
        await AssertProblem(await adminA.PostAsJsonAsync("/api/alliances",
            new AllianceRequest(null, fx.Data.CompanyC, "PERCENTAGE", 150, "USD", today, today.AddDays(5), null)), HttpStatusCode.BadRequest, "validation");

        var adminB = await fx.ClientAsync("admin.b@test.local");
        Assert.Equal(HttpStatusCode.Forbidden, (await adminB.PostAsJsonAsync("/api/alliances",
            new AllianceRequest(fx.Data.CompanyA, fx.Data.CompanyB, "FIXED", 5, "USD", today, today.AddDays(5), null))).StatusCode);
    }

    [Fact]
    public async Task Company_admins_can_not_escalate_privileges()
    {
        var adminB = await fx.ClientAsync("admin.b@test.local");
        await AssertProblem(await adminB.PostAsJsonAsync("/api/users",
            new CreateUserRequest(null, null, "SUPER_ADMIN", "X", "Y", "evil@test.local", null, Password)), HttpStatusCode.Forbidden, "forbidden");
        await AssertProblem(await adminB.PostAsJsonAsync("/api/users",
            new CreateUserRequest(fx.Data.CompanyA, null, "COMPANY_ADMIN", "X", "Y", "evil2@test.local", null, Password)), HttpStatusCode.Forbidden, "forbidden");
        await AssertProblem(await adminB.PostAsJsonAsync("/api/users",
            new CreateUserRequest(null, fx.Data.BranchB1, "OPERATOR", "X", "Y", "evil3@test.local", null, Password)), (HttpStatusCode)422, "role_company_mismatch");

        var agentId = (await adminB.GetFromJsonAsync<PagedResult<UserDto>>("/api/users?search=agent.b"))!.Items.Single().UserId;
        var grant = await adminB.PutAsJsonAsync($"/api/users/{agentId}/permissions/{Permissions.AuditExport}", new PermissionExceptionRequest(true, null, null));
        Assert.Equal(HttpStatusCode.Forbidden, grant.StatusCode);
    }
}
