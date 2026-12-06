namespace Invoicing.Application.Tests.Fakes;

internal class FakeUnitOfWork : IUnitOfWork
{
    public int CommitCount { get; private set; }
    public List<CancellationToken> ReceivedTokens { get; } = [];

    public Task CommitAsync(CancellationToken cancellationToken)
    {
        CommitCount++;
        ReceivedTokens.Add(cancellationToken);
        return Task.CompletedTask;
    }
}
