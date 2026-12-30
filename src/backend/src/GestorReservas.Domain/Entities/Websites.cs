using GestorReservas.Domain.Common;

namespace GestorReservas.Domain.Entities;

/// <summary>Una web de una empresa que envía sus reservas a una dirección privada (bloque 12).</summary>
public class WebsiteConnection : SoftDeletableEntity
{
    public Guid WebsiteConnectionId { get; set; }
    public Guid CompanyId { get; set; }
    /// <summary>Sucursal a la que quedan las reservas de esta web.</summary>
    public Guid BranchId { get; set; }
    public string Name { get; set; } = "";
    public string? Url { get; set; }
    /// <summary>SHA-256 de la clave de la dirección privada. La clave solo se muestra al crearla.</summary>
    public string KeyHash { get; set; } = "";
    /// <summary>Codes.WebsitePayment: cómo pagan los clientes de esta web.</summary>
    public string PaymentMode { get; set; } = "";
    /// <summary>DMY o MDY: cómo leer fechas como 05/01/2027.</summary>
    public string DateOrder { get; set; } = "DMY";
    /// <summary>JSON { dato: nombre que usa la web }. Null = se reconocen los nombres comunes.</summary>
    public string? FieldMap { get; set; }
    public bool IsActive { get; set; } = true;

    public Branch? Branch { get; set; }
    public ICollection<WebsiteProduct> Products { get; set; } = [];
}

/// <summary>Qué tour es un producto de la web. TourScheduleId null = según la hora que mande la web.</summary>
public class WebsiteProduct : SoftDeletableEntity
{
    public Guid WebsiteProductId { get; set; }
    public Guid WebsiteConnectionId { get; set; }
    public string ExternalProduct { get; set; } = "";
    public Guid TourId { get; set; }
    public Guid? TourScheduleId { get; set; }
}

/// <summary>Una reserva recibida de una web, tal como llegó. No se elimina: es el origen de la reserva creada.</summary>
public class WebsiteBooking : AuditableEntity
{
    public Guid WebsiteBookingId { get; set; }
    public Guid WebsiteConnectionId { get; set; }
    public Guid CompanyId { get; set; }
    /// <summary>Número de la reserva en la web, o una huella de los datos si no lo manda.</summary>
    public string ExternalReference { get; set; } = "";
    public string? ExternalProduct { get; set; }
    /// <summary>JSON { nombre: valor } con los datos recibidos.</summary>
    public string Payload { get; set; } = "";
    public DateTime ReceivedAt { get; set; }
    /// <summary>REVIEW, CREATED o DISCARDED (Codes.WebBooking).</summary>
    public string Status { get; set; } = "";
    /// <summary>Código de lo que hay que revisar.</summary>
    public string? Issue { get; set; }
    public string? IssueDetail { get; set; }
    public Guid? ReservationId { get; set; }
    /// <summary>Lo que el cliente ya le pagó a la operadora en su web.</summary>
    public decimal? PaidAmount { get; set; }

    public Reservation? Reservation { get; set; }
}
