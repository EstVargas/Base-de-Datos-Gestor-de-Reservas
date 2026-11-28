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
}
