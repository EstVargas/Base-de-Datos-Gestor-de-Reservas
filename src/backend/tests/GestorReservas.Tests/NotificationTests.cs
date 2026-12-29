using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text;
using GestorReservas.Application.Common;
using GestorReservas.Application.Notifications;
using GestorReservas.Application.Reservations;
using GestorReservas.Application.Tours;
using GestorReservas.Infrastructure.Notifications;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using static GestorReservas.Tests.DatabaseFixture;

namespace GestorReservas.Tests;

/// <summary>Avisos por correo al cliente y a las empresas: confirmada, cancelada y no show.</summary>
[Collection(DatabaseCollection.Name)]
public sealed class NotificationTests(DatabaseFixture fx) : IAsyncLifetime
{
    private static readonly DateOnly InTwoWeeks = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(14);

    public Task InitializeAsync() { fx.Clock.Reset(); return Task.CompletedTask; }
    public Task DisposeAsync() { fx.Clock.Reset(); return Task.CompletedTask; }

    /// <summary>Tres personas: dos correos distintos (uno repetido con mayúsculas) y una sin correo.</summary>
    private async Task<ReservationDto> BookAsync(params string?[] emails)
    {
        var s = await fx.NewScheduleAsync(capacity: 10);
        return await PostAsync<ReservationDto>(await fx.ClientAsync("agent.b@test.local"), "/api/reservations",
            new CreateReservationRequest(s.TourScheduleId, InTwoWeeks, null,
                emails.Select((e, i) => new ParticipantRequest("Persona", $"Numero {i}", e, null, null)).ToList()));
    }

    private async Task<List<(string Event, string Recipient)>> QueuedAsync(Guid reservationId)
    {
        using var scope = fx.Factory.Services.CreateScope();
        var rows = await fx.NewDbContext(scope).Notifications.IgnoreQueryFilters().AsNoTracking()
            .Where(n => n.ReservationId == reservationId && n.NotificationTemplate!.EventType != NotificationEvents.Created)
            .Select(n => new { n.NotificationTemplate!.EventType, n.Recipient }).ToListAsync();
        return rows.Select(r => (r.EventType, r.Recipient)).Order().ToList();
    }

    [Fact]
    public async Task Confirming_emails_the_reservant_and_every_customer_address_once()
    {
        var r = await BookAsync("ana@cliente.test", "ANA@cliente.test", null, "luis@cliente.test");
        await PostAsync<ReservationDto>(await fx.ClientAsync("operator.a@test.local"), $"/api/reservations/{r.ReservationId}/confirm", new { });

        var queued = await QueuedAsync(r.ReservationId);
        Assert.Equal(3, queued.Count);
        Assert.Contains((NotificationEvents.Confirmed, "b1@test.local"), queued);
        Assert.Contains((NotificationEvents.CustomerConfirmed, "luis@cliente.test"), queued);
        Assert.Single(queued, q => q.Recipient.Equals("ana@cliente.test", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Cancelling_emails_both_companies_and_the_customer_without_the_reason()
    {
        var r = await BookAsync("ana@cliente.test");
        await PostAsync<ReservationDto>(await fx.ClientAsync("agent.b@test.local"), $"/api/reservations/{r.ReservationId}/cancel",
            new ReasonRequest("Motivo interno"));

        Assert.Equal(new[]
        {
            (NotificationEvents.Cancelled, "b1@test.local"),
            (NotificationEvents.Cancelled, "operadora-a@test.local"),
            (NotificationEvents.CustomerCancelled, "ana@cliente.test"),
        }, await QueuedAsync(r.ReservationId));

        var sender = new FakeSender();
        await DispatchAsync(sender);
        var sent = sender.Sent.Where(m => m.ReservationId == r.ReservationId).ToList();
        Assert.All(sent, m => Assert.DoesNotContain("{{", m.Subject + m.Body));
        Assert.Contains("Motivo interno", sent.Single(m => m.Recipient == "b1@test.local").Body);
        var customer = sent.Single(m => m.Recipient == "ana@cliente.test").Body;
        Assert.DoesNotContain("Motivo interno", customer);
        Assert.Contains("OPERADORA-A: operadora-a@test.local", customer);
    }

    [Fact]
    public async Task No_show_emails_the_reservant_and_the_customer()
    {
        var r = await BookAsync("ana@cliente.test");
        var url = $"/api/reservations/{r.ReservationId}";
        var op = await fx.ClientAsync("operator.a@test.local");
        await PostAsync<ReservationDto>(op, url + "/confirm", new { });
        fx.Clock.Advance(TimeSpan.FromDays(16));
        await PostAsync<ReservationDto>(op, url + "/no-show", new ReasonRequest("No llegaron"));

        var queued = await QueuedAsync(r.ReservationId);
        Assert.Contains((NotificationEvents.NoShow, "b1@test.local"), queued);
        Assert.Contains((NotificationEvents.CustomerNoShow, "ana@cliente.test"), queued);
    }

    [Fact]
    public async Task Changing_the_pickup_time_emails_the_customer_again()
    {
        var op = await fx.ClientAsync("operator.a@test.local");
        var tour = await PostAsync<TourDto>(op, "/api/tours",
            new TourRequest(null, "AV-" + Guid.NewGuid().ToString("N")[..6], "Tour con pick up", null, 180, null, null, OffersPickup: true));
        await PostAsync<TourDto>(op, $"/api/tours/{tour.TourId}/status", new StatusRequest("ACTIVE"));
        var schedule = await PostAsync<ScheduleDto>(op, $"/api/tours/{tour.TourId}/schedules", new ScheduleRequest("09:00", 20, 80m, "USD", EveryDay));
        var r = await PostAsync<ReservationDto>(await fx.ClientAsync("agent.b@test.local"), "/api/reservations",
            new CreateReservationRequest(schedule.TourScheduleId, InTwoWeeks, null,
                [new ParticipantRequest("Ana", "Mora", "ana@cliente.test", null, null)], Pickup: new PickupRequest("CUSTOM", "Hotel Playa", null)));
        await PostAsync<ReservationDto>(op, $"/api/reservations/{r.ReservationId}/confirm", new ConfirmRequest("07:15"));
        await PostAsync<ReservationDto>(op, $"/api/reservations/{r.ReservationId}/pickup-time", new PickupTimeRequest("07:30"));

        Assert.Contains((NotificationEvents.CustomerPickupChanged, "ana@cliente.test"), await QueuedAsync(r.ReservationId));
        var sender = new FakeSender();
        await DispatchAsync(sender);
        Assert.Contains(sender.Sent, m => m.Recipient == "ana@cliente.test" && m.Body.Contains("Pick up: 07:30 en Hotel Playa."));
    }

    [Fact]
    public async Task Email_is_used_only_when_a_mail_server_is_configured()
    {
        Assert.IsType<LogNotificationSender>(fx.Factory.Services.GetRequiredService<INotificationSender>());
        await using var withMail = fx.Factory.WithWebHostBuilder(b => b.UseSetting("Smtp:Host", "smtp.test.local"));
        Assert.IsType<SmtpNotificationSender>(withMail.Services.GetRequiredService<INotificationSender>());
    }

    [Fact]
    public async Task Temporary_failures_are_retried_for_a_day_and_permanent_ones_are_not()
    {
        await DispatchAsync(new FakeSender()); // vacía lo que dejaron otras pruebas
        var r = await BookAsync("ana@cliente.test");

        // Servidor caído: sigue PENDING y no cuenta como procesado.
        Assert.Equal(0, await DispatchAsync(new FakeSender(new TransientNotificationException("caído", serverUnavailable: true))));
        Assert.Equal(("PENDING", "caído"), await StatusAsync(r.ReservationId));

        // Un día después se da por perdido.
        fx.Clock.Advance(TimeSpan.FromHours(25));
        await DispatchAsync(new FakeSender(new TransientNotificationException("caído", serverUnavailable: true)));
        Assert.Equal(("ERROR", "caído"), await StatusAsync(r.ReservationId));
        fx.Clock.Reset();

        var rejected = await BookAsync("ana@cliente.test");
        await DispatchAsync(new FakeSender(new InvalidOperationException("no existe")));
        Assert.Equal(("ERROR", "no existe"), await StatusAsync(rejected.ReservationId));
    }

    private async Task<int> DispatchAsync(INotificationSender sender)
    {
        using var scope = fx.Factory.Services.CreateScope();
        var dispatcher = new NotificationDispatcher(fx.NewDbContext(scope), sender, fx.Clock);
        int total = 0, n;
        do total += n = await dispatcher.SendPendingAsync(CancellationToken.None);
        while (n == NotificationDispatcher.BatchSize);
        return total;
    }

    private async Task<(string, string?)> StatusAsync(Guid reservationId)
    {
        using var scope = fx.Factory.Services.CreateScope();
        var n = await fx.NewDbContext(scope).Notifications.IgnoreQueryFilters().AsNoTracking().SingleAsync(x => x.ReservationId == reservationId);
        return (n.Status, n.ErrorMessage);
    }

    private sealed class FakeSender(Exception? failure = null) : INotificationSender
    {
        public List<NotificationMessage> Sent { get; } = [];
        public Task SendAsync(NotificationMessage message, CancellationToken ct)
        {
            if (failure is not null) throw failure;
            Sent.Add(message);
            return Task.CompletedTask;
        }
    }
}

/// <summary>El emisor real contra un servidor SMTP mínimo dentro de la prueba (no usa la base).</summary>
public sealed class SmtpSenderTests
{
    private static readonly NotificationMessage Message =
        new(Guid.NewGuid(), Guid.NewGuid(), "EMAIL", "ana@cliente.test", "Reserva\r\nconfirmada", "Hola Ana, pick up 07:15.");

    private static SmtpNotificationSender Sender(int port, bool tls = false) => new(Options.Create(
        new SmtpOptions { Host = "127.0.0.1", Port = port, From = "avisos@test.local", UseTls = tls, TimeoutSeconds = 5 }));

    [Fact]
    public async Task Sends_the_message()
    {
        using var server = new FakeSmtp("250 ok");
        await Sender(server.Port).SendAsync(Message, CancellationToken.None);
        var data = await server.Received;
        Assert.Contains("RCPT TO:<ana@cliente.test>", data);
        Assert.Contains("Subject: Reserva confirmada", data);
        Assert.Contains("Hola Ana, pick up 07:15.", data);
    }

    [Fact]
    public async Task Tells_temporary_failures_from_permanent_ones()
    {
        using (var busy = new FakeSmtp("450 try later"))
            Assert.False((await Assert.ThrowsAsync<TransientNotificationException>(
                () => Sender(busy.Port).SendAsync(Message, CancellationToken.None))).ServerUnavailable);

        using (var unknown = new FakeSmtp("550 no such user"))
            Assert.IsNotType<TransientNotificationException>(await Assert.ThrowsAnyAsync<Exception>(
                () => Sender(unknown.Port).SendAsync(Message, CancellationToken.None)));

        // Un servidor sin STARTTLS: no se manda nada sin cifrar.
        using (var plain = new FakeSmtp("250 ok"))
            Assert.True((await Assert.ThrowsAsync<TransientNotificationException>(
                () => Sender(plain.Port, tls: true).SendAsync(Message, CancellationToken.None))).ServerUnavailable);
    }

    private sealed class FakeSmtp : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        public int Port { get; }
        public Task<string> Received { get; }

        public FakeSmtp(string rcptReply)
        {
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            Received = RunAsync(rcptReply);
        }

        private async Task<string> RunAsync(string rcptReply)
        {
            using var client = await _listener.AcceptTcpClientAsync();
            using var reader = new StreamReader(client.GetStream());
            await using var writer = new StreamWriter(client.GetStream(), new UTF8Encoding(false)) { NewLine = "\r\n", AutoFlush = true };
            var log = new StringBuilder();
            await writer.WriteLineAsync("220 test");
            var inData = false;
            while (await reader.ReadLineAsync() is { } line)
            {
                log.AppendLine(line);
                if (inData)
                {
                    if (line != ".") continue;
                    inData = false;
                    await writer.WriteLineAsync("250 ok");
                    continue;
                }
                inData = line == "DATA";
                await writer.WriteLineAsync(inData ? "354 go" : line.StartsWith("RCPT") ? rcptReply : line == "QUIT" ? "221 bye" : "250 ok");
                if (line == "QUIT") break;
            }
            return log.ToString();
        }

        public void Dispose() => _listener.Dispose();
    }
}
