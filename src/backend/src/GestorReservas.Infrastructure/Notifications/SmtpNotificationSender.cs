using System.Net.Sockets;
using GestorReservas.Application.Notifications;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace GestorReservas.Infrastructure.Notifications;

/// <summary>Cuenta de correo que envía los avisos. Sirve cualquier proveedor con SMTP. Sin Host no se envían correos.</summary>
public sealed class SmtpOptions
{
    public const string Section = "Smtp";
    public string? Host { get; set; }
    public int Port { get; set; } = 587;
    public string? User { get; set; }
    public string? Password { get; set; }
    /// <summary>Remitente. Si falta, se usa User.</summary>
    public string? From { get; set; }
    public string FromName { get; set; } = "Gestor de Reservas";
    /// <summary>La conexión siempre va cifrada. False solo para un servidor de pruebas local.</summary>
    public bool UseTls { get; set; } = true;
    public int TimeoutSeconds { get; set; } = 20;
}

/// <summary>Envía los avisos por correo con MailKit (licencia MIT).</summary>
public sealed class SmtpNotificationSender(IOptions<SmtpOptions> options) : INotificationSender
{
    private readonly SmtpOptions _smtp = options.Value;

    public async Task SendAsync(NotificationMessage message, CancellationToken ct)
    {
        if (message.Channel != "EMAIL")
            throw new NotSupportedException($"Channel {message.Channel} is not supported.");

        var from = string.IsNullOrWhiteSpace(_smtp.From) ? _smtp.User : _smtp.From;
        if (string.IsNullOrWhiteSpace(from))
            throw new TransientNotificationException("Smtp:From or Smtp:User is not set.", serverUnavailable: true);

        var email = new MimeMessage();
        email.From.Add(new MailboxAddress(_smtp.FromName, from));
        email.To.Add(MailboxAddress.Parse(message.Recipient));
        email.Subject = (message.Subject ?? "").ReplaceLineEndings(" ");
        email.Body = new TextPart("plain") { Text = message.Body };

        using var client = new SmtpClient { Timeout = Math.Max(1, _smtp.TimeoutSeconds) * 1000 };
        try
        {
            // 465 cifra desde el inicio; los demás puertos tienen que aceptar STARTTLS o no se manda la clave.
            var security = !_smtp.UseTls ? SecureSocketOptions.None
                : _smtp.Port == 465 ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls;
            await client.ConnectAsync(_smtp.Host!, _smtp.Port, security, ct);
            if (!string.IsNullOrWhiteSpace(_smtp.User))
                await client.AuthenticateAsync(_smtp.User, _smtp.Password ?? "", ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            throw new TransientNotificationException($"Mail server {_smtp.Host}:{_smtp.Port}: {ex.Message}", serverUnavailable: true, ex);
        }

        try
        {
            await client.SendAsync(email, ct);
        }
        catch (SmtpCommandException ex) when ((int)ex.StatusCode is >= 400 and < 500)
        {
            throw new TransientNotificationException(ex.Message, serverUnavailable: false, ex);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested
            && ex is IOException or SocketException or TimeoutException or OperationCanceledException or ServiceNotConnectedException or SmtpProtocolException)
        {
            throw new TransientNotificationException(ex.Message, serverUnavailable: true, ex);
        }

        try
        {
            await client.DisconnectAsync(true, CancellationToken.None);
        }
        catch (Exception)
        {
            // El correo ya fue aceptado: fallar aquí haría que se enviara dos veces.
        }
    }
}
