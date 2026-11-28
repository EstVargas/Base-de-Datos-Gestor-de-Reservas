using GestorReservas.Domain.Common;

namespace GestorReservas.Domain.Entities;

public class NotificationTemplate : AuditableEntity
{
    public Guid NotificationTemplateId { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public string EventType { get; set; } = "";
    /// <summary>EMAIL o WHATSAPP.</summary>
    public string Channel { get; set; } = "";
    public string? Subject { get; set; }
    public string Body { get; set; } = "";
    public string LanguageCode { get; set; } = "es";
    public bool IsActive { get; set; } = true;
}

public class Notification : AuditableEntity
{
    public Guid NotificationId { get; set; }
    public Guid ReservationId { get; set; }
    public Guid NotificationTemplateId { get; set; }
    public string Channel { get; set; } = "";
    public string Recipient { get; set; } = "";
    /// <summary>PENDING, SENT, DELIVERED o ERROR.</summary>
    public string Status { get; set; } = "PENDING";
    public DateTime? SentAt { get; set; }
    public DateTime? DeliveredAt { get; set; }
    public string? ErrorMessage { get; set; }

    public Reservation? Reservation { get; set; }
    public NotificationTemplate? NotificationTemplate { get; set; }
}

public class AuditLog : AuditableEntity
{
    public Guid AuditLogId { get; set; }
    public Guid? UserId { get; set; }
    public Guid? CompanyId { get; set; }
    public Guid? BranchId { get; set; }
    public DateTime OccurredAt { get; set; }
    public string Action { get; set; } = "";
    public string EntityName { get; set; } = "";
    public string RecordId { get; set; } = "";
    public string? PreviousValues { get; set; }
    public string? NewValues { get; set; }
    public string? IpAddress { get; set; }
    public string? UserAgent { get; set; }
    public Guid CorrelationId { get; set; }
    /// <summary>USER, SYSTEM o INTEGRATION.</summary>
    public string ActorType { get; set; } = "USER";
}

public class FileAttachment : SoftDeletableEntity
{
    public Guid FileAttachmentId { get; set; }
    public Guid? ReservationId { get; set; }
    public Guid? CompanyId { get; set; }
    public Guid? TourId { get; set; }
    public Guid? ParticipantId { get; set; }
    public string FileName { get; set; } = "";
    public string StoragePath { get; set; } = "";
    public string MimeType { get; set; } = "";
    public long FileSize { get; set; }
    public DateTime UploadedAt { get; set; }
    public Guid UploadedBy { get; set; }
}

public class ReservationStatusHistory : AuditableEntity
{
    public Guid ReservationStatusHistoryId { get; set; }
    public Guid ReservationId { get; set; }
    public Guid? PreviousStatusId { get; set; }
    public Guid NewStatusId { get; set; }
    public Guid ChangedBy { get; set; }
    public DateTime ChangedAt { get; set; }
    public string? Notes { get; set; }
}

public class PriceHistory : AuditableEntity
{
    public Guid PriceHistoryId { get; set; }
    public Guid TourScheduleId { get; set; }
    public decimal? PreviousPrice { get; set; }
    public decimal NewPrice { get; set; }
    public string CurrencyCode { get; set; } = "";
    public DateTime EffectiveFrom { get; set; }
    public Guid ChangedBy { get; set; }
    public string? Reason { get; set; }
}
