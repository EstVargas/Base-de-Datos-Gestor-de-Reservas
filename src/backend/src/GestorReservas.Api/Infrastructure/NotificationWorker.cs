using GestorReservas.Application.Notifications;

namespace GestorReservas.Api.Infrastructure;

/// <summary>Cada pocos segundos envía los avisos pendientes. Un error no detiene el ciclo: se reintenta en la próxima vuelta.</summary>
public sealed class NotificationWorker(IServiceScopeFactory scopes, IConfiguration config, ILogger<NotificationWorker> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromSeconds(Math.Max(5, config.GetValue("Notifications:IntervalSeconds", 30)));
        using var timer = new PeriodicTimer(interval);
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                var dispatcher = scope.ServiceProvider.GetRequiredService<NotificationDispatcher>();
                while (await dispatcher.SendPendingAsync(stoppingToken) == NotificationDispatcher.BatchSize) { }
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Sending notifications failed; retrying in {Interval}", interval);
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
