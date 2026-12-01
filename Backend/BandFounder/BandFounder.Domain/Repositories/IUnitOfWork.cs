namespace BandFounder.Domain.Repositories;

public interface IUnitOfWork
{
    Task ExecuteInTransactionAsync(Func<Task> action);

    // The operation loads and saves its own state after the account lock is acquired.
    Task ExecuteForAccountAsync(Guid accountId, Func<Task> action);

    Task ExecuteArtistCatalogWriteAsync(Func<Task> action);

    // Take this lock inside a transaction before reading or writing the shared artist catalog.
    Task LockArtistCatalogAsync();
}
