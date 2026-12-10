using GestorReservas.Application.Notifications;
using Microsoft.Extensions.Logging;

namespace GestorReservas.Infrastructure.Notifications;

/// <summary>
/// Emisor del MVP: no manda nada, solo deja el aviso en el log. Cuando haya correo (SMTP, SendGrid) o WhatsApp,
/// se registra otro <see cref="INotificationSender"/> en DependencyInjection.
/// </summary>
public sealed class LogNotificationSender(ILogger<LogNotificationSender> logger) : INotificationSender
{
    public Task SendAsync(NotificationMessage message, CancellationToken ct)
    {
        logger.LogInformation(
            "Notification {NotificationId} for reservation {ReservationId} via {Channel} to {Recipient}: {Subject}",
            message.NotificationId, message.ReservationId, message.Channel, message.Recipient, message.Subject);
        return Task.CompletedTask;
    }
}
