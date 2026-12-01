using System.Data;
using BandFounder.Domain.Exceptions;
using BandFounder.Domain.Repositories;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BandFounder.Infrastructure;

public sealed class UnitOfWork : IUnitOfWork
{
    private const int WriteRetryLimit = 8;

    private readonly BandFounderDbContext _dbContext;

    public UnitOfWork(BandFounderDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task ExecuteInTransactionAsync(Func<Task> action)
    {
        var strategy = _dbContext.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(() => RunOnceAsync(action, IsolationLevel.Unspecified));
    }

    public Task ExecuteForAccountAsync(Guid accountId, Func<Task> action) =>
        RetryWriteAsync(async () =>
        {
            var locked = await _dbContext.Database.SqlQuery<Guid>(
                $"""SELECT "Id" AS "Value" FROM "Account" WHERE "Id" = {accountId} FOR NO KEY UPDATE""")
                .ToListAsync();
            if (locked.Count == 0)
            {
                throw new ItemNotFoundException("Account not found.");
            }

            // Repository queries must materialize the state observed after acquiring the lock.
            _dbContext.ChangeTracker.Clear();
            await action();
        });

    public Task ExecuteArtistCatalogWriteAsync(Func<Task> action) =>
        RetryWriteAsync(async () =>
        {
            await LockArtistCatalogAsync();
            await action();
        });

    public async Task LockArtistCatalogAsync()
    {
        // Artist and genre enrichment is shared across accounts. Keep the read and first-fill write together.
        if (_dbContext.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("The artist catalog lock requires a transaction.");
        }

        const string lockKey = "BandFounder.ArtistCatalog";
        await _dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({lockKey}, 0))");
    }

    private async Task RetryWriteAsync(Func<Task> action)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await RunOnceAsync(action, IsolationLevel.ReadCommitted);
                return;
            }
            catch (Exception exception) when (attempt < WriteRetryLimit && IsRetryableWriteFailure(exception))
            {
                _dbContext.ChangeTracker.Clear();
                await Task.Delay(20 * attempt * attempt + Random.Shared.Next(0, 40));
            }
        }
    }

    private async Task RunOnceAsync(Func<Task> action, IsolationLevel isolationLevel)
    {
        await using var transaction = isolationLevel == IsolationLevel.Unspecified
            ? await _dbContext.Database.BeginTransactionAsync()
            : await _dbContext.Database.BeginTransactionAsync(isolationLevel);

        try
        {
            await action();
            await transaction.CommitAsync();
        }
        catch
        {
            try
            {
                await transaction.RollbackAsync();
            }
            catch (InvalidOperationException)
            {
                // PostgreSQL may have already aborted the transaction.
            }

            throw;
        }
    }

    private static bool IsRetryableWriteFailure(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException
                {
                    SqlState: PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected
                } or PostgresException
                {
                    SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "PK_Genres"
                })
            {
                return true;
            }
        }

        return false;
    }
}
