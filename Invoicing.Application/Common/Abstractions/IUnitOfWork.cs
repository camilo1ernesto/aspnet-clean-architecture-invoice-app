namespace Invoicing.Application;

public interface IUnitOfWork
{
    /// <exception cref="Common.Exceptions.ConcurrencyConflictException">Another request changed the same data.</exception>
    Task CommitAsync(CancellationToken cancellationToken);

    /// <summary>Discards all pending changes and loaded state so an operation can be retried from scratch.</summary>
    void Reset();
}
