using System.Net;
using System.Net.Http.Json;
using GestorReservas.Application.Common;
using GestorReservas.Application.Companies;
using GestorReservas.Application.Notifications;
using GestorReservas.Application.Reservations;
using GestorReservas.Application.Tours;
using GestorReservas.Domain.Common;
using GestorReservas.Domain.Entities;
using static GestorReservas.Tests.DatabaseFixture;

namespace GestorReservas.Tests;

/// <summary>Bloque 9: direcciones obligatorias, características del tour y pick up confirmado por la operadora.</summary>
[Collection(DatabaseCollection.Name)]
public sealed class PickupTests(DatabaseFixture fx) : IAsyncLifetime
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

    /// <summary>Un tour activo con pick up, transporte y almuerzo, y un horario a las 09:00.</summary>
    private async Task<(TourDto Tour, ScheduleDto Schedule)> PickupTourAsync()
    {
        var op = await fx.ClientAsync("operator.a@test.local");
        var code = "PU-" + Guid.NewGuid().ToString("N")[..6];
        var tour = await PostAsync<TourDto>(op, "/api/tours", new TourRequest(null, code, "Tour con pick up", null, 180, null, null,
            [new TourFeatureRequest("PICKUP", null), new TourFeatureRequest("food", "Almuerzo típico"), new TourFeatureRequest("TRANSPORT", null)]));
        await PostAsync<TourDto>(op, $"/api/tours/{tour.TourId}/status", new StatusRequest(Codes.Status.Active));
        var schedule = await PostAsync<ScheduleDto>(op, $"/api/tours/{tour.TourId}/schedules",
            new ScheduleRequest("09:00", 20, 80m, "USD", EveryDay));
        return (tour, schedule);
    }

    private async Task<HttpResponseMessage> BookAsync(Guid scheduleId, PickupRequest? pickup) =>
        await (await fx.ClientAsync("agent.b@test.local")).PostAsJsonAsync("/api/reservations",
            new CreateReservationRequest(scheduleId, InTwoWeeks, null, People(2), pickup));

    private async Task<ReservationDto> BookOkAsync(Guid scheduleId, PickupRequest? pickup)
    {
        var response = await BookAsync(scheduleId, pickup);
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<ReservationDto>())!;
    }

    [Fact]
    public async Task Companies_and_branches_need_an_address()
    {
        var sa = await fx.ClientAsync(SuperAdminEmail);
        var company = await sa.PostAsJsonAsync("/api/companies", new CompanyRequest("SIN-DIR", "Sin dirección S.A.", "Sin dirección",
            Codes.CompanyType.Reservant, null, null, null, null, "CR", "USD", "America/Costa_Rica"));
        await AssertProblem(company, HttpStatusCode.BadRequest, "validation");
        Assert.Contains("\"address\"", await company.Content.ReadAsStringAsync());

        var branch = await sa.PostAsJsonAsync($"/api/companies/{fx.Data.CompanyB}/branches",
            new BranchRequest("SIN-DIR", "Sin dirección", null, null, "  ", "CR", "America/Costa_Rica"));
        await AssertProblem(branch, HttpStatusCode.BadRequest, "validation");
    }

    [Fact]
    public async Task Tour_features_are_saved_replaced_and_validated()
    {
        var (tour, _) = await PickupTourAsync();
        Assert.True(tour.OffersPickup);
        Assert.Equal(["PICKUP", "TRANSPORT", "FOOD"], tour.Features.Select(f => f.Code));
        Assert.Equal("Almuerzo típico", tour.Features.Single(f => f.Code == "FOOD").Details);
        Assert.Equal("Oficina OPERADORA-A, San José", tour.OperatorAddress);

        var op = await fx.ClientAsync("operator.a@test.local");
        var request = new TourRequest(null, tour.Code, tour.Name, null, 180, null, null,
            [new TourFeatureRequest("FOOD", "Desayuno"), new TourFeatureRequest("EQUIPMENT", "Casco")]);
        var updated = await PutAsync<TourDto>(op, $"/api/tours/{tour.TourId}", request);
        Assert.False(updated.OffersPickup);
        Assert.Equal(["FOOD", "EQUIPMENT"], updated.Features.Select(f => f.Code));
        Assert.Equal("Desayuno", updated.Features[0].Details);

        // Volver a poner una que se quitó no choca con la fila borrada.
        updated = await PutAsync<TourDto>(op, $"/api/tours/{tour.TourId}", request with { Features = [new TourFeatureRequest("PICKUP", null)] });
        Assert.True(updated.OffersPickup);

        // Sin Features al editar, se quedan las que tiene.
        updated = await PutAsync<TourDto>(op, $"/api/tours/{tour.TourId}", request with { Features = null, Name = "Otro nombre" });
        Assert.Equal(["PICKUP"], updated.Features.Select(f => f.Code));

        // Características propias: varias, con nombre, y se pueden renombrar en mayúsculas sin duplicarse.
        updated = await PutAsync<TourDto>(op, $"/api/tours/{tour.TourId}", request with { Features =
            [new TourFeatureRequest("PICKUP", null), new TourFeatureRequest("CUSTOM", "2 horas", "Kayak"), new TourFeatureRequest("custom", null, "Snorkel")] });
        Assert.Equal(["PICKUP", "CUSTOM", "CUSTOM"], updated.Features.Select(f => f.Code));
        Assert.Equal(["Kayak", "Snorkel"], updated.Features.Where(f => f.Code == "CUSTOM").Select(f => f.Name));
        updated = await PutAsync<TourDto>(op, $"/api/tours/{tour.TourId}", request with { Features =
            [new TourFeatureRequest("CUSTOM", "3 horas", "KAYAK")] });
        Assert.Equal("KAYAK", Assert.Single(updated.Features).Name);
        Assert.Equal("3 horas", updated.Features[0].Details);
        await AssertProblem(await op.PutAsJsonAsync($"/api/tours/{tour.TourId}", request with { Features = [new TourFeatureRequest("CUSTOM", null, " ")] }),
            HttpStatusCode.BadRequest, "validation");
        await AssertProblem(await op.PutAsJsonAsync($"/api/tours/{tour.TourId}", request with
            { Features = [new TourFeatureRequest("CUSTOM", null, "Kayak"), new TourFeatureRequest("CUSTOM", null, "kayak")] }), HttpStatusCode.BadRequest, "validation");

        await AssertProblem(await op.PutAsJsonAsync($"/api/tours/{tour.TourId}", request with { Features = [new TourFeatureRequest("SPA", null)] }),
            HttpStatusCode.BadRequest, "validation");
        await AssertProblem(await op.PutAsJsonAsync($"/api/tours/{tour.TourId}", request with
            { Features = [new TourFeatureRequest("FOOD", null), new TourFeatureRequest("food", null)] }), HttpStatusCode.BadRequest, "validation");
    }

    [Fact]
    public async Task Tour_without_pickup_means_the_customer_goes_to_the_office()
    {
        var s = await fx.NewScheduleAsync(capacity: 10);
        var r = await BookOkAsync(s.TourScheduleId, null);
        Assert.Equal("OWN_WAY", r.Pickup.Type);
        Assert.Equal("Oficina OPERADORA-A, San José", r.Pickup.Address);
        Assert.False(r.Pickup.NeedsTime);
        Assert.False(r.OffersPickup);

        await AssertProblem(await BookAsync(s.TourScheduleId, new PickupRequest("CUSTOM", "Hotel X", null)),
            (HttpStatusCode)422, "pickup_not_offered");

        // Se confirma sin hora.
        var op = await fx.ClientAsync("operator.a@test.local");
        var confirmed = await PostAsync<ReservationDto>(op, $"/api/reservations/{r.ReservationId}/confirm", new { });
        Assert.Equal("CONFIRMED", confirmed.Status);
        Assert.Null(confirmed.Pickup.Time);
    }

    [Fact]
    public async Task Pickup_place_is_chosen_when_booking()
    {
        var (_, s) = await PickupTourAsync();

        await AssertProblem(await BookAsync(s.TourScheduleId, null), HttpStatusCode.BadRequest, "validation");
        await AssertProblem(await BookAsync(s.TourScheduleId, new PickupRequest("CUSTOM", " ", null)), HttpStatusCode.BadRequest, "validation");

        var usual = await BookOkAsync(s.TourScheduleId, new PickupRequest("branch", "ignored", "Lobby"));
        Assert.Equal("BRANCH", usual.Pickup.Type);
        Assert.Equal("Hotel B1, Tamarindo", usual.Pickup.Address);
        Assert.Equal("Lobby", usual.Pickup.Notes);
        Assert.True(usual.Pickup.NeedsTime);

        var custom = await BookOkAsync(s.TourScheduleId, new PickupRequest("CUSTOM", "Hotel Playa, Flamingo", null));
        Assert.Equal("Hotel Playa, Flamingo", custom.Pickup.Address);

        var own = await BookOkAsync(s.TourScheduleId, new PickupRequest("OWN_WAY", null, null));
        Assert.Equal("Oficina OPERADORA-A, San José", own.Pickup.Address);
        Assert.False(own.Pickup.NeedsTime);

        var list = await (await fx.ClientAsync("operator.a@test.local"))
            .GetFromJsonAsync<PagedResult<ReservationSummary>>($"/api/reservations?from={InTwoWeeks:yyyy-MM-dd}&to={InTwoWeeks:yyyy-MM-dd}&pageSize=200");
        Assert.Equal("Hotel Playa, Flamingo", list!.Items.Single(x => x.ReservationId == custom.ReservationId).Pickup.Address);
    }

    [Fact]
    public async Task Operator_confirms_with_a_pickup_time_before_the_tour()
    {
        var (_, s) = await PickupTourAsync();
        var r = await BookOkAsync(s.TourScheduleId, new PickupRequest("CUSTOM", "Hotel Playa, Flamingo", null));
        var op = await fx.ClientAsync("operator.a@test.local");
        var url = $"/api/reservations/{r.ReservationId}/confirm";

        await AssertProblem(await op.PostAsync(url, null), HttpStatusCode.BadRequest, "validation");
        await AssertProblem(await op.PostAsJsonAsync(url, new ConfirmRequest("9:5x")), HttpStatusCode.BadRequest, "validation");
        await AssertProblem(await op.PostAsJsonAsync(url, new ConfirmRequest("09:00")), HttpStatusCode.BadRequest, "validation");

        var confirmed = await PostAsync<ReservationDto>(op, url, new ConfirmRequest("07:15"));
        Assert.Equal("CONFIRMED", confirmed.Status);
        Assert.Equal("07:15", confirmed.Pickup.Time);

        // La operadora puede cambiar la hora después; la reservante no.
        var changed = await PostAsync<ReservationDto>(op, $"/api/reservations/{r.ReservationId}/pickup-time", new PickupTimeRequest("07:30"));
        Assert.Equal("07:30", changed.Pickup.Time);
        var agent = await fx.ClientAsync("agent.b@test.local");
        Assert.Equal(HttpStatusCode.Forbidden,
            (await agent.PostAsJsonAsync($"/api/reservations/{r.ReservationId}/pickup-time", new PickupTimeRequest("07:00"))).StatusCode);

        // Otro lugar: vuelve a Solicitada y la hora se borra para confirmarla otra vez.
        var moved = await PutAsync<ReservationDto>(agent, $"/api/reservations/{r.ReservationId}",
            new UpdateReservationRequest(s.TourScheduleId, InTwoWeeks, People(2), new PickupRequest("BRANCH", null, null)));
        Assert.Equal("REQUESTED", moved.Status);
        Assert.Equal("Hotel B1, Tamarindo", moved.Pickup.Address);
        Assert.Null(moved.Pickup.Time);

        // Cambiar solo los participantes sin tocar el pick up (Pickup NULL) lo deja igual.
        var same = await PutAsync<ReservationDto>(agent, $"/api/reservations/{r.ReservationId}",
            new UpdateReservationRequest(s.TourScheduleId, InTwoWeeks, People(2)));
        Assert.Equal("BRANCH", same.Pickup.Type);
    }

    [Fact]
    public async Task Pickup_time_can_only_change_on_confirmed_reservations_with_pickup()
    {
        var (_, s) = await PickupTourAsync();
        var op = await fx.ClientAsync("operator.a@test.local");
        var requested = await BookOkAsync(s.TourScheduleId, new PickupRequest("BRANCH", null, null));
        await AssertProblem(await op.PostAsJsonAsync($"/api/reservations/{requested.ReservationId}/pickup-time", new PickupTimeRequest("07:00")),
            (HttpStatusCode)422, "not_confirmed");

        var own = await BookOkAsync(s.TourScheduleId, new PickupRequest("OWN_WAY", null, null));
        await PostAsync<ReservationDto>(op, $"/api/reservations/{own.ReservationId}/confirm", new { });
        await AssertProblem(await op.PostAsJsonAsync($"/api/reservations/{own.ReservationId}/pickup-time", new PickupTimeRequest("07:00")),
            (HttpStatusCode)422, "no_pickup");
    }

    [Fact]
    public void Pickup_sentence_for_notifications()
    {
        var office = new Company { Address = "Oficina Central, Liberia" };
        var tour = new TourSchedule { Tour = new Tour { OperatorCompany = office } };
        var r = new Reservation { PickupType = "CUSTOM", PickupAddress = "Hotel Playa", PickupNotes = "Lobby", PickupTime = new TimeOnly(7, 15), TourSchedule = tour };
        Assert.Equal("Pick up: 07:15 en Hotel Playa (Lobby).", NotificationDispatcher.PickupInfo(r, "es"));
        Assert.Equal("Pick-up: 07:15 at Hotel Playa (Lobby).", NotificationDispatcher.PickupInfo(r, "en"));

        r.PickupTime = null;
        Assert.Equal("Pick up: hora por confirmar en Hotel Playa (Lobby).", NotificationDispatcher.PickupInfo(r, "es"));

        r.PickupType = "OWN_WAY";
        Assert.Equal("Meeting point: the operator's office, Oficina Central, Liberia.", NotificationDispatcher.PickupInfo(r, "en"));

        r.PickupType = null;
        Assert.Equal("", NotificationDispatcher.PickupInfo(r, "es"));
    }
}
