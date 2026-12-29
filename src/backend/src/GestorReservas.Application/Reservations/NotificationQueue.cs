using GestorReservas.Application.Abstractions;
using GestorReservas.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace GestorReservas.Application.Reservations;

/// <summary>Eventos que generan una notificación (spec 2.11).</summary>
public static class NotificationEvents
{
    public const string Created = "RESERVATION_CREATED";
    public const string Modified = "RESERVATION_MODIFIED";
    public const string Confirmed = "RESERVATION_CONFIRMED";
    public const string Rejected = "RESERVATION_REJECTED";
    public const string Cancelled = "RESERVATION_CANCELLED";
    public const string NoShow = "RESERVATION_NO_SHOW";

    // Avisos al cliente: texto propio, sin el motivo interno que escriben las empresas.
    public const string CustomerConfirmed = "RESERVATION_CONFIRMED_CUSTOMER";
    public const string CustomerPickupChanged = "RESERVATION_PICKUP_CHANGED_CUSTOMER";
    public const string CustomerCancelled = "RESERVATION_CANCELLED_CUSTOMER";
    public const string CustomerNoShow = "RESERVATION_NO_SHOW_CUSTOMER";
}

/// <summary>
/// Deja la notificación en estado PENDING en la tabla Notification. El envío lo hace
/// NotificationDispatcher con un INotificationSender, sin tocar la lógica de reservas.
/// </summary>
public sealed class NotificationQueue(IAppDbContext db, ILogger<NotificationQueue> logger)
{
    public const string DefaultLanguage = "es";

    public Task QueueAsync(Guid reservationId, string eventType, string? recipient, CancellationToken ct) =>
        QueueAsync(reservationId, eventType, [recipient], ct);

    /// <summary>Un aviso por cada correo distinto. Los vacíos se ignoran: sin correo no hay a quién avisar.</summary>
    public async Task QueueAsync(Guid reservationId, string eventType, IEnumerable<string?> recipients, CancellationToken ct)
    {
        var emails = recipients.Where(e => !string.IsNullOrWhiteSpace(e)).Select(e => e!.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (emails.Count == 0)
            return;
        var template = await db.NotificationTemplates
            .Where(t => t.EventType == eventType && t.Channel == "EMAIL" && t.IsActive && t.LanguageCode == DefaultLanguage)
            .Select(t => new { t.NotificationTemplateId })
            .FirstOrDefaultAsync(ct);
        if (template is null)
        {
            logger.LogWarning("No active email template for {EventType}; run database/seed/02_Plantillas.sql", eventType);
            return;
        }
        foreach (var email in emails)
            db.Notifications.Add(new Notification
            {
                NotificationId = Guid.CreateVersion7(),
                ReservationId = reservationId,
                NotificationTemplateId = template.NotificationTemplateId,
                Channel = "EMAIL",
                Recipient = email,
                Status = "PENDING",
            });
    }
}
