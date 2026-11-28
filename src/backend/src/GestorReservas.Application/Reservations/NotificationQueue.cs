using GestorReservas.Application.Abstractions;
using GestorReservas.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace GestorReservas.Application.Reservations;

/// <summary>Eventos que generan una notificación (spec 2.11).</summary>
public static class NotificationEvents
{
    public const string Created = "RESERVATION_CREATED";
    public const string Modified = "RESERVATION_MODIFIED";
    public const string Confirmed = "RESERVATION_CONFIRMED";
    public const string Rejected = "RESERVATION_REJECTED";
    public const string Cancelled = "RESERVATION_CANCELLED";
}

/// <summary>
/// Deja la notificación en estado PENDING en la tabla Notification. El envío real (correo, WhatsApp) lo hará un
/// INotificationSender en el paso 4, sin tocar la lógica de reservas.
/// </summary>
public sealed class NotificationQueue(IAppDbContext db)
{
    public const string DefaultLanguage = "es";

    public async Task QueueAsync(Guid reservationId, string eventType, string? recipient, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(recipient))
            return; // sin correo registrado no hay a quién avisar
        var template = await db.NotificationTemplates
            .Where(t => t.EventType == eventType && t.Channel == "EMAIL" && t.IsActive && t.LanguageCode == DefaultLanguage)
            .Select(t => new { t.NotificationTemplateId })
            .FirstOrDefaultAsync(ct);
        if (template is null)
            return; // plantillas en database/seed/02_Plantillas.sql
        db.Notifications.Add(new Notification
        {
            NotificationId = Guid.CreateVersion7(),
            ReservationId = reservationId,
            NotificationTemplateId = template.NotificationTemplateId,
            Channel = "EMAIL",
            Recipient = recipient.Trim(),
            Status = "PENDING",
        });
    }
}
