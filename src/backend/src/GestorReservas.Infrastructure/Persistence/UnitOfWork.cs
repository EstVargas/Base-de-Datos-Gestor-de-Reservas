using GestorReservas.Application.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace GestorReservas.Infrastructure.Persistence;

public sealed class UnitOfWork(AppDbContext db) : IUnitOfWork
{
    public Task<T> InTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken ct = default)
    {
        // Con EnableRetryOnFailure, una transacción manual debe correr dentro de la estrategia de reintentos.
        var strategy = db.Database.CreateExecutionStrategy();
        return strategy.ExecuteAsync(async innerCt =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(innerCt);
            var result = await work(innerCt);
            await tx.CommitAsync(innerCt);
            return result;
        }, ct);
    }

    public Task LockScheduleAsync(Guid tourScheduleId, CancellationToken ct = default) =>
        db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT TourScheduleId FROM dbo.TourSchedule WITH (UPDLOCK, ROWLOCK) WHERE TourScheduleId = {tourScheduleId}", ct);

    public Task LockAllianceAsync(Guid allianceId, CancellationToken ct = default) =>
        db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT AllianceId FROM dbo.Alliance WITH (UPDLOCK, ROWLOCK) WHERE AllianceId = {allianceId}", ct);
}
