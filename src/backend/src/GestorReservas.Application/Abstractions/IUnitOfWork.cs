namespace GestorReservas.Application.Abstractions;

/// <summary>Transacciones y bloqueos que no se pueden expresar con DbSet.</summary>
public interface IUnitOfWork
{
    /// <summary>Ejecuta el trabajo en una transacción, con reintentos ante fallos transitorios de conexión.</summary>
    Task<T> InTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken ct = default);

    /// <summary>
    /// Bloquea la fila del horario hasta el final de la transacción (UPDLOCK).
    /// Dos reservas del mismo horario se ejecutan una después de la otra, así no se vende el último cupo dos veces.
    /// </summary>
    Task LockScheduleAsync(Guid tourScheduleId, CancellationToken ct = default);

    /// <summary>
    /// Bloquea la fila de la alianza hasta el final de la transacción (UPDLOCK). Así dos reservas a crédito no pasan
    /// juntas el límite, y dos liquidaciones no toman las mismas reservas.
    /// </summary>
    Task LockAllianceAsync(Guid allianceId, CancellationToken ct = default);
}
