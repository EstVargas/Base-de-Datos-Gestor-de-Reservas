using System.Net;
using System.Net.Http.Json;
using GestorReservas.Application.Common;
using GestorReservas.Application.Tours;
using GestorReservas.Domain.Common;
using static GestorReservas.Tests.DatabaseFixture;

namespace GestorReservas.Tests;

/// <summary>Bloque 10: cada operadora tiene su lista de lo que incluyen los tours, y solo el administrador la maneja.</summary>
[Collection(DatabaseCollection.Name)]
public sealed class InclusionTests(DatabaseFixture fx)
{
    private static async Task AssertProblem(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == status, $"Expected {(int)status} {code}, got {(int)response.StatusCode}: {body}");
        Assert.Contains($"\"title\":\"{code}\"", body);
    }

    private static string Unique(string name) => $"{name} {Guid.NewGuid().ToString("N")[..5]}";

    private async Task<InclusionItemDto> ItemAsync(HttpClient admin, string name) =>
        await PostAsync<InclusionItemDto>(admin, $"/api/companies/{fx.Data.CompanyA}/inclusions", new InclusionItemRequest(name));

    [Fact]
    public async Task Only_the_company_admin_manages_the_list()
    {
        var admin = await fx.ClientAsync("admin.a@test.local");
        var op = await fx.ClientAsync("operator.a@test.local");
        var url = $"/api/companies/{fx.Data.CompanyA}/inclusions";

        Assert.Equal(HttpStatusCode.Forbidden, (await op.PostAsJsonAsync(url, new InclusionItemRequest("Guía"))).StatusCode);

        var name = Unique("Binoculares");
        var item = await ItemAsync(admin, name);
        Assert.Equal(name, item.Name);
        await AssertProblem(await admin.PostAsJsonAsync(url, new InclusionItemRequest(name.ToUpperInvariant())), HttpStatusCode.Conflict, "duplicate_name");
        await AssertProblem(await admin.PostAsJsonAsync(url, new InclusionItemRequest(" ")), HttpStatusCode.BadRequest, "validation");

        // El operador ve la lista para mostrarla, pero no la cambia.
        Assert.Contains((await op.GetFromJsonAsync<List<InclusionItemDto>>(url))!, i => i.InclusionItemId == item.InclusionItemId);
        Assert.Equal(HttpStatusCode.Forbidden, (await op.PutAsJsonAsync($"/api/inclusions/{item.InclusionItemId}", new InclusionItemRequest("x"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await op.DeleteAsync($"/api/inclusions/{item.InclusionItemId}")).StatusCode);

        // Otra empresa no puede tocar la lista de A, y una reservante no tiene lista.
        var adminB = await fx.ClientAsync("admin.b@test.local");
        Assert.Equal(HttpStatusCode.Forbidden, (await adminB.PostAsJsonAsync(url, new InclusionItemRequest("x"))).StatusCode);
        await AssertProblem(await adminB.PostAsJsonAsync($"/api/companies/{fx.Data.CompanyB}/inclusions", new InclusionItemRequest("x")),
            (HttpStatusCode)422, "not_an_operator");
    }

    [Fact]
    public async Task Admin_creates_a_tour_with_what_it_includes_and_reservants_see_it()
    {
        var admin = await fx.ClientAsync("admin.a@test.local");
        var guide = await ItemAsync(admin, Unique("Guía"));
        var binoculars = await ItemAsync(admin, Unique("Binoculares"));
        var transport = await ItemAsync(admin, Unique("Transporte"));

        var code = "INC-" + Guid.NewGuid().ToString("N")[..6];
        var tour = await PostAsync<TourDto>(admin, "/api/tours", new TourRequest(null, code, "Parque Nacional", null, 240, null, null,
            Inclusions: [new(guide.InclusionItemId, null), new(binoculars.InclusionItemId, " 8 unidades ")]));
        Assert.Equal(2, tour.Inclusions.Count);
        Assert.Equal("8 unidades", tour.Inclusions.Single(i => i.InclusionItemId == binoculars.InclusionItemId).Details);

        // Cambiar: quitar la guía, agregar transporte, cambiar el detalle.
        tour = await PutAsync<TourDto>(admin, $"/api/tours/{tour.TourId}", new TourRequest(null, code, "Parque Nacional", null, 240, null, null,
            Inclusions: [new(binoculars.InclusionItemId, "10 unidades"), new(transport.InclusionItemId, null)]));
        Assert.Equal([binoculars.InclusionItemId, transport.InclusionItemId], tour.Inclusions.Select(i => i.InclusionItemId).Order());
        // Volver a poner la guía no choca con la fila quitada.
        tour = await PutAsync<TourDto>(admin, $"/api/tours/{tour.TourId}", new TourRequest(null, code, "Parque Nacional", null, 240, null, null,
            Inclusions: [new(guide.InclusionItemId, null), new(binoculars.InclusionItemId, "10 unidades"), new(transport.InclusionItemId, null)]));
        Assert.Equal(3, tour.Inclusions.Count);

        // El operador puede editar el tour sin tocar lo que incluye, pero no cambiarlo.
        var op = await fx.ClientAsync("operator.a@test.local");
        var edited = await PutAsync<TourDto>(op, $"/api/tours/{tour.TourId}", new TourRequest(null, code, "Parque Nacional Santa Rosa", null, 240, null, null));
        Assert.Equal(3, edited.Inclusions.Count);
        Assert.Equal(HttpStatusCode.Forbidden, (await op.PutAsJsonAsync($"/api/tours/{tour.TourId}",
            new TourRequest(null, code, "Parque", null, 240, null, null, Inclusions: []))).StatusCode);

        // Solo se pueden usar cosas de la lista de la empresa.
        await AssertProblem(await admin.PutAsJsonAsync($"/api/tours/{tour.TourId}", new TourRequest(null, code, "Parque", null, 240, null, null,
            Inclusions: [new(Guid.NewGuid(), null)])), HttpStatusCode.BadRequest, "validation");

        // La reservante aliada lo ve al reservar.
        await PostAsync<TourDto>(admin, $"/api/tours/{tour.TourId}/status", new StatusRequest(Codes.Status.Active));
        var agent = await fx.ClientAsync("agent.b@test.local");
        var seen = (await agent.GetFromJsonAsync<TourDto>($"/api/tours/{tour.TourId}"))!;
        Assert.Contains(seen.Inclusions, i => i.Name == binoculars.Name && i.Details == "10 unidades");

        // Renombrar cambia el nombre en el tour; quitar de la lista lo quita del tour.
        await PutAsync<InclusionItemDto>(admin, $"/api/inclusions/{guide.InclusionItemId}", new InclusionItemRequest(guide.Name + " bilingüe"));
        (await admin.DeleteAsync($"/api/inclusions/{transport.InclusionItemId}")).EnsureSuccessStatusCode();
        var after = (await admin.GetFromJsonAsync<TourDto>($"/api/tours/{tour.TourId}"))!;
        Assert.Equal(2, after.Inclusions.Count);
        Assert.Contains(after.Inclusions, i => i.Name == guide.Name + " bilingüe");
        Assert.DoesNotContain((await admin.GetFromJsonAsync<List<InclusionItemDto>>($"/api/companies/{fx.Data.CompanyA}/inclusions"))!,
            i => i.InclusionItemId == transport.InclusionItemId);

        // El administrador también elimina tours.
        (await admin.DeleteAsync($"/api/tours/{tour.TourId}")).EnsureSuccessStatusCode();
    }
}
