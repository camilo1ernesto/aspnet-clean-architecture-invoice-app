using Invoicing.Application.Common.Exceptions;

namespace Invoicing.Application.Tests.Fakes;

internal class FakeUnitOfWork : IUnitOfWork
{
    public int CommitCount { get; private set; }
    public int ResetCount { get; private set; }
    public List<CancellationToken> ReceivedTokens { get; } = [];

    /// <summary>The next N commits fail with a concurrency conflict, as the real unit of work would.</summary>
    public int ConflictsToThrow { get; set; }

    public Action? OnCommitted { get; set; }
    public Action? OnReset { get; set; }

    public Task CommitAsync(CancellationToken cancellationToken)
    {
        ReceivedTokens.Add(cancellationToken);
        if (ConflictsToThrow > 0)
        {
            ConflictsToThrow--;
            throw new ConcurrencyConflictException();
        }

        CommitCount++;
        OnCommitted?.Invoke();
        return Task.CompletedTask;
    }

    public void Reset()
    {
        ResetCount++;
        OnReset?.Invoke();
    }
}
