using System.Net;
using System.Net.Http.Json;
using GestorReservas.Application.Alliances;
using GestorReservas.Application.Common;
using GestorReservas.Application.Companies;
using GestorReservas.Application.Tours;
using GestorReservas.Application.Users;
using GestorReservas.Domain.Common;
using static GestorReservas.Tests.DatabaseFixture;

namespace GestorReservas.Tests;

/// <summary>Una alianza solo vale cuando la reservante la acepta, y la reservante se entera si cambian las condiciones.</summary>
[Collection(DatabaseCollection.Name)]
public sealed class AllianceTests(DatabaseFixture fx)
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow);

    private static async Task AssertProblem(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == status, $"Expected {(int)status} {code}, got {(int)response.StatusCode}: {body}");
        Assert.Contains($"\"title\":\"{code}\"", body);
    }

    private sealed record Setup(string Code, Guid ReservantId, HttpClient AdminA, HttpClient Admin, AllianceRequest Request, AllianceDto Alliance);

    /// <summary>Reservante nueva con sucursal y administrador, y una alianza que le propone la operadora A.</summary>
    private async Task<Setup> ProposeAsync()
    {
        var code = "P" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var sa = await fx.ClientAsync(SuperAdminEmail);
        var company = await PostAsync<CompanyDto>(sa, "/api/companies", new CompanyRequest(code, code + " S.A.", code, Codes.CompanyType.Reservant,
            null, null, null, "San José, Costa Rica", "CR", "USD", "America/Costa_Rica"));
        await PostAsync<BranchDto>(sa, $"/api/companies/{company.CompanyId}/branches",
            new BranchRequest(code + "1", "Sucursal", null, null, "Tamarindo, Guanacaste", "CR", "America/Costa_Rica"));
        var email = $"admin.{code.ToLower()}@test.local";
        await PostAsync<UserDto>(sa, "/api/users", new CreateUserRequest(company.CompanyId, null, Codes.Role.CompanyAdmin, "A", "B", email, null, Password));

        var adminA = await fx.ClientAsync("admin.a@test.local");
        var request = new AllianceRequest(null, company.CompanyId, "PERCENTAGE", 10m, "USD", Today, Today.AddDays(60), null);
        var alliance = await PostAsync<AllianceDto>(adminA, "/api/alliances", request);
        return new Setup(code, company.CompanyId, adminA, await fx.ClientAsync(email), request, alliance);
    }

    private static Task<HttpResponseMessage> Accept(HttpClient client, AllianceDto a) =>
        client.PostAsJsonAsync($"/api/alliances/{a.AllianceId}/accept", new AcceptAllianceRequest(a.TermsToken));

    private static async Task<List<BranchDto>> Branches(HttpClient client, Guid companyId) =>
        (await client.GetFromJsonAsync<List<BranchDto>>($"/api/companies/{companyId}/branches"))!;

    private static async Task<int> ToursOfA(HttpClient client, Guid companyA) =>
        (await client.GetFromJsonAsync<PagedResult<TourSummary>>($"/api/tours?operatorCompanyId={companyA}"))!.Total;

    [Fact]
    public async Task A_pending_alliance_shares_nothing_until_the_reservant_accepts()
    {
        var s = await ProposeAsync();
        Assert.Equal("PENDING", s.Alliance.Status);

        // Ninguna de las dos ve datos de la otra.
        Assert.Equal(HttpStatusCode.NotFound, (await s.AdminA.GetAsync($"/api/companies/{s.ReservantId}")).StatusCode);
        Assert.Empty(await Branches(s.AdminA, s.ReservantId));
        Assert.Equal(HttpStatusCode.NotFound, (await s.Admin.GetAsync($"/api/companies/{fx.Data.CompanyA}")).StatusCode);
        Assert.Equal(0, await ToursOfA(s.Admin, fx.Data.CompanyA));

        // Las dos sí ven la propuesta, con el nombre de la otra empresa. Una tercera no.
        Assert.Equal("OPERADORA-A", (await s.Admin.GetFromJsonAsync<List<AllianceDto>>("/api/alliances?status=PENDING"))!.Single().OperatorName);
        Assert.Contains((await s.AdminA.GetFromJsonAsync<List<AllianceDto>>("/api/alliances"))!, a => a.ReservantName == s.Code);
        var adminB = await fx.ClientAsync("admin.b@test.local");
        Assert.Equal(HttpStatusCode.NotFound, (await adminB.GetAsync($"/api/alliances/{s.Alliance.AllianceId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Accept(adminB, s.Alliance)).StatusCode);

        Assert.Equal("ACTIVE", (await AcceptAsync(s.Admin, s.Alliance)).Status);
        Assert.Single(await Branches(s.AdminA, s.ReservantId));
        Assert.True(await ToursOfA(s.Admin, fx.Data.CompanyA) > 0);
        await AssertProblem(await Accept(s.Admin, s.Alliance), (HttpStatusCode)422, "alliance_not_pending");
    }

    [Fact]
    public async Task Only_the_reservant_can_activate_a_pending_alliance()
    {
        var s = await ProposeAsync();
        var sa = await fx.ClientAsync(SuperAdminEmail);
        foreach (var client in new[] { s.AdminA, sa })
        {
            await AssertProblem(await Accept(client, s.Alliance), HttpStatusCode.Forbidden, "forbidden");
            foreach (var status in new[] { "ACTIVE", "SUSPENDED", "FINISHED" })
                await AssertProblem(await client.PostAsJsonAsync($"/api/alliances/{s.Alliance.AllianceId}/status", new StatusRequest(status)),
                    (HttpStatusCode)422, "alliance_not_accepted");
        }
        await AssertProblem(await s.AdminA.PostAsJsonAsync("/api/alliances", s.Request), HttpStatusCode.Conflict, "alliance_overlap");
    }

    [Fact]
    public async Task Accepting_needs_the_terms_that_were_reviewed()
    {
        var s = await ProposeAsync();
        var edited = await PutAsync<AllianceDto>(s.AdminA, $"/api/alliances/{s.Alliance.AllianceId}", s.Request with { CommissionValue = 5m });
        await AssertProblem(await Accept(s.Admin, s.Alliance), HttpStatusCode.Conflict, "alliance_terms_changed");

        var byTour = await PutAsync<AllianceDto>(s.AdminA, $"/api/alliances/{s.Alliance.AllianceId}/tour-commissions",
            new[] { new TourCommissionDto(fx.Data.TourId, null, "PERCENTAGE", 1m) });
        await AssertProblem(await Accept(s.Admin, edited), HttpStatusCode.Conflict, "alliance_terms_changed");
        Assert.Equal("ACTIVE", (await AcceptAsync(s.Admin, byTour)).Status);
    }

    [Fact]
    public async Task A_rejected_withdrawn_or_finished_alliance_can_not_be_revived()
    {
        var s = await ProposeAsync();
        var url = $"/api/alliances/{s.Alliance.AllianceId}";
        Assert.Equal(HttpStatusCode.Forbidden, (await s.AdminA.PostAsync(url + "/reject", null)).StatusCode);
        (await s.Admin.PostAsync(url + "/reject", null)).EnsureSuccessStatusCode();
        await AssertProblem(await s.AdminA.PostAsJsonAsync(url + "/status", new StatusRequest("ACTIVE")), (HttpStatusCode)422, "alliance_closed");
        await AssertProblem(await s.AdminA.PutAsJsonAsync(url, s.Request), (HttpStatusCode)422, "alliance_closed");
        Assert.Empty(await Branches(s.AdminA, s.ReservantId));

        // Puede proponer otra y retirarla.
        var second = await PostAsync<AllianceDto>(s.AdminA, "/api/alliances", s.Request);
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Admin.DeleteAsync($"/api/alliances/{second.AllianceId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await s.AdminA.DeleteAsync($"/api/alliances/{second.AllianceId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Accept(s.Admin, second)).StatusCode);

        // Una finalizada tampoco se reabre sin que la reservante acepte otra vez.
        var third = await PostAsync<AllianceDto>(s.AdminA, "/api/alliances", s.Request);
        await AcceptAsync(s.Admin, third);
        await PostAsync<AllianceDto>(s.AdminA, $"/api/alliances/{third.AllianceId}/status", new StatusRequest("FINISHED"));
        await AssertProblem(await s.AdminA.PostAsJsonAsync($"/api/alliances/{third.AllianceId}/status", new StatusRequest("ACTIVE")),
            (HttpStatusCode)422, "alliance_closed");
        await AssertProblem(await s.AdminA.DeleteAsync($"/api/alliances/{third.AllianceId}"), (HttpStatusCode)422, "alliance_not_pending");
    }

    [Fact]
    public async Task The_reservant_sees_what_changed_after_it_accepted()
    {
        var s = await ProposeAsync();
        var url = $"/api/alliances/{s.Alliance.AllianceId}";
        // Editar antes de aceptar no es un aviso: la reservante ya lo revisa al aceptar.
        var edited = await PutAsync<AllianceDto>(s.AdminA, url, s.Request with { CommissionValue = 12m });
        await AcceptAsync(s.Admin, edited);
        Assert.Empty((await s.Admin.GetFromJsonAsync<List<AllianceChangeDto>>("/api/alliances/changes"))!);

        await PutAsync<AllianceDto>(s.AdminA, url, s.Request with { CommissionValue = 8m, CreditEnabled = true, CreditLimit = 500m, EndDate = Today.AddDays(30) });
        await PutAsync<AllianceDto>(s.AdminA, url + "/tour-commissions", new[] { new TourCommissionDto(fx.Data.TourId, null, "FIXED", 3m) });
        await PutAsync<AllianceDto>(s.AdminA, url + "/tour-commissions", Array.Empty<TourCommissionDto>());

        var changes = (await s.Admin.GetFromJsonAsync<List<AllianceChangeDto>>("/api/alliances/changes"))!;
        var general = changes.Where(c => c.TourName is null).ToDictionary(c => c.Field);
        Assert.Equal(["CommissionValue", "CreditEnabled", "CreditLimit", "EndDate"], general.Keys.Order());
        Assert.Equal((12m, 8m), (decimal.Parse(general["CommissionValue"].Previous!), decimal.Parse(general["CommissionValue"].Current!)));
        Assert.Null(general["CreditLimit"].Previous);
        Assert.All(changes, c => Assert.Equal("OPERADORA-A", c.OperatorName));

        var tour = changes.Where(c => c is { TourName: "Tour al volcán", Field: "CommissionValue" }).ToList();
        Assert.Equal(2, tour.Count);
        Assert.Null(tour[0].Current);  // la más nueva: se quitó
        Assert.Null(tour[1].Previous); // la anterior: se agregó

        // Otra reservante no ve estos cambios.
        var adminB = await fx.ClientAsync("admin.b@test.local");
        Assert.DoesNotContain((await adminB.GetFromJsonAsync<List<AllianceChangeDto>>("/api/alliances/changes"))!, c => c.AllianceId == s.Alliance.AllianceId);
    }
}
