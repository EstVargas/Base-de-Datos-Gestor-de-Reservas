using GestorReservas.Application.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace GestorReservas.Application.Notifications;

/// <summary>Un aviso ya armado con su plantilla, listo para enviar.</summary>
public sealed record NotificationMessage(
    Guid NotificationId, Guid ReservationId, string Channel, string Recipient, string? Subject, string Body);

/// <summary>
/// Canal de envío (correo, WhatsApp). En el MVP solo existe el que escribe en el log; un emisor real se agrega
/// después registrando otra implementación, sin tocar la lógica de reservas.
/// </summary>
public interface INotificationSender
{
    Task SendAsync(NotificationMessage message, CancellationToken ct);
}

/// <summary>Toma los avisos PENDING de la tabla Notification, los arma con su plantilla y los envía.</summary>
public sealed class NotificationDispatcher(IAppDbContext db, INotificationSender sender, IClock clock)
{
    public const int BatchSize = 50;

    /// <summary>Envía hasta <see cref="BatchSize"/> avisos pendientes. Devuelve cuántos procesó.</summary>
    public async Task<int> SendPendingAsync(CancellationToken ct)
    {
        var pending = await db.Notifications.IgnoreQueryFilters()
            .Where(n => n.Status == "PENDING")
            .OrderBy(n => n.CreatedAt)
            .Take(BatchSize)
            .Include(n => n.NotificationTemplate)
            .Include(n => n.Reservation!).ThenInclude(r => r.TourSchedule!).ThenInclude(s => s.Tour!).ThenInclude(t => t.OperatorCompany)
            .ToListAsync(ct);
        if (pending.Count == 0)
            return 0;

        var reservationIds = pending.Select(n => n.ReservationId).Distinct().ToList();
        var lastNotes = (await db.ReservationStatusHistories.IgnoreQueryFilters()
                .Where(h => reservationIds.Contains(h.ReservationId))
                .Select(h => new { h.ReservationId, h.ChangedAt, h.Notes })
                .ToListAsync(ct))
            .GroupBy(h => h.ReservationId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(h => h.ChangedAt).First().Notes);

        foreach (var n in pending)
        {
            try
            {
                var values = Placeholders(n.Reservation!, lastNotes.GetValueOrDefault(n.ReservationId), n.NotificationTemplate!.LanguageCode);
                var message = new NotificationMessage(n.NotificationId, n.ReservationId, n.Channel, n.Recipient,
                    Render(n.NotificationTemplate!.Subject, values), Render(n.NotificationTemplate.Body, values)!);
                await sender.SendAsync(message, ct);
                n.Status = "SENT";
                n.SentAt = clock.UtcNow;
                n.ErrorMessage = null;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                n.Status = "ERROR";
                n.ErrorMessage = ex.Message.Length > 1000 ? ex.Message[..1000] : ex.Message;
            }
        }
        await db.SaveChangesAsync(ct);
        return pending.Count;
    }

    /// <summary>Código corto que se muestra al cliente: los primeros 8 caracteres del id.</summary>
    public static string ShortCode(Guid id) => id.ToString("N")[..8].ToUpperInvariant();

    private static Dictionary<string, string> Placeholders(Domain.Entities.Reservation r, string? reason, string? language) => new()
    {
        ["PickupInfo"] = PickupInfo(r, language),
        ["ReservationCode"] = ShortCode(r.ReservationId),
        ["TourName"] = r.TourSchedule?.Tour?.Name ?? "",
        ["TourDate"] = r.TourDate.ToString("yyyy-MM-dd"),
        ["StartTime"] = r.TourSchedule?.StartTime.ToString("HH:mm") ?? "",
        ["Participants"] = r.NumberOfParticipants.ToString(),
        ["Reason"] = r.CancellationReason ?? reason ?? "",
    };

    /// <summary>Una frase con el pick up, en el idioma de la plantilla. Vacía en reservas anteriores al bloque 9.</summary>
    public static string PickupInfo(Domain.Entities.Reservation r, string? language)
    {
        var es = language != "en";
        var place = string.IsNullOrWhiteSpace(r.PickupNotes) ? r.PickupAddress : $"{r.PickupAddress} ({r.PickupNotes})";
        var time = r.PickupTime?.ToString("HH:mm") ?? (es ? "hora por confirmar" : "time to be confirmed");
        var office = r.TourSchedule?.Tour?.OperatorCompany?.Address;
        return r.PickupType switch
        {
            "BRANCH" or "CUSTOM" => es ? $"Pick up: {time} en {place}." : $"Pick-up: {time} at {place}.",
            "OWN_WAY" when !string.IsNullOrWhiteSpace(office) => es ? $"Punto de encuentro: oficina de la operadora, {office}." : $"Meeting point: the operator's office, {office}.",
            "OWN_WAY" => es ? "Punto de encuentro: oficina de la operadora." : "Meeting point: the operator's office.",
            _ => "",
        };
    }

    /// <summary>Reemplaza {{Clave}} por su valor; las claves desconocidas quedan como están.</summary>
    public static string? Render(string? template, IReadOnlyDictionary<string, string> values)
    {
        if (template is null)
            return null;
        foreach (var (key, value) in values)
            template = template.Replace("{{" + key + "}}", value, StringComparison.Ordinal);
        return template;
    }
}
