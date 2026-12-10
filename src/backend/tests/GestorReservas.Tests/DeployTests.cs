using System.Net;
using System.Net.Http.Json;
using GestorReservas.Application.Admin;
using GestorReservas.Application.Notifications;
using GestorReservas.Application.Reservations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GestorReservas.Tests;

/// <summary>Paso 4: envío de avisos y reporte de facturación.</summary>
[Collection(DatabaseCollection.Name)]
public sealed class DeployTests(DatabaseFixture fx)
{
    private static readonly DateOnly InTwoWeeks = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(14);

    private async Task<ReservationDto> BookAsync(int people)
    {
        var s = await fx.NewScheduleAsync(capacity: 10);
        var agent = await fx.ClientAsync("agent.b@test.local");
        var response = await agent.PostAsJsonAsync("/api/reservations", new CreateReservationRequest(s.TourScheduleId, InTwoWeeks, null,
            Enumerable.Range(1, people).Select(i => new ParticipantRequest("Persona", $"Numero {i}", null, null, null)).ToList()));
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<ReservationDto>())!;
    }

    [Fact]
    public async Task Pending_notifications_are_rendered_and_marked_sent()
    {
        var r = await BookAsync(2);
        using var scope = fx.Factory.Services.CreateScope();
        var sender = new RecordingSender();
        var db = fx.NewDbContext(scope);
        var dispatcher = new NotificationDispatcher(db, sender, new FixedClock());
        while (await dispatcher.SendPendingAsync(CancellationToken.None) == NotificationDispatcher.BatchSize) { }

        var message = Assert.Single(sender.Sent, m => m.ReservationId == r.ReservationId);
        Assert.Contains(NotificationDispatcher.ShortCode(r.ReservationId), message.Body);
        Assert.DoesNotContain("{{", message.Body);
        var row = await db.Notifications.IgnoreQueryFilters().AsNoTracking().SingleAsync(n => n.ReservationId == r.ReservationId);
        Assert.Equal("SENT", row.Status);
        Assert.NotNull(row.SentAt);
    }

    [Fact]
    public async Task Billing_counts_confirmed_reservations_per_company_and_month_for_the_super_admin_only()
    {
        var r = await BookAsync(3);
        var op = await fx.ClientAsync("operator.a@test.local");
        (await op.PostAsJsonAsync($"/api/reservations/{r.ReservationId}/confirm", new { })).EnsureSuccessStatusCode();

        var sa = await fx.ClientAsync(DatabaseFixture.SuperAdminEmail);
        var rows = await sa.GetFromJsonAsync<List<BillingRowDto>>($"/api/billing?year={InTwoWeeks.Year}");
        var month = $"{InTwoWeeks.Year:D4}-{InTwoWeeks.Month:D2}";
        var oper = Assert.Single(rows!, x => x.Month == month && x.CompanyId == fx.Data.CompanyA);
        var reservant = Assert.Single(rows!, x => x.Month == month && x.CompanyId == fx.Data.CompanyB);
        Assert.True(oper.ConfirmedReservations >= 1 && oper.Participants >= 3);
        Assert.Equal("OPERATOR", oper.CompanyType);
        // La operadora A también tiene reservas con otras reservantes (pruebas de liquidaciones), así que puede tener más.
        Assert.True(reservant.ConfirmedReservations >= 1 && oper.ConfirmedReservations >= reservant.ConfirmedReservations);

        var adminB = await fx.ClientAsync("admin.b@test.local");
        Assert.Equal(HttpStatusCode.Forbidden, (await adminB.GetAsync("/api/billing")).StatusCode);
    }

    private sealed class RecordingSender : INotificationSender
    {
        public List<NotificationMessage> Sent { get; } = [];
        public Task SendAsync(NotificationMessage message, CancellationToken ct) { Sent.Add(message); return Task.CompletedTask; }
    }

    private sealed class FixedClock : Application.Abstractions.IClock
    {
        public DateTime UtcNow => DateTime.UtcNow;
    }
}
