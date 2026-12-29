using GestorReservas.Application.Notifications;
using Microsoft.Extensions.Logging;

namespace GestorReservas.Infrastructure.Notifications;

/// <summary>
/// Se usa cuando no hay servidor de correo configurado (Smtp:Host): no manda nada, solo deja el aviso en el log.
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
