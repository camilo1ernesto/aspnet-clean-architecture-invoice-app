using Invoicing.Domain.Numbering;

namespace Invoicing.Application.Tests.Fakes;

/// <summary>
/// Mimics the real sequence: a reserved value is pending until the unit of work commits, and is
/// discarded on reset or when the operation ends without a commit.
/// </summary>
internal class FakeDocumentNumberSequence : IDocumentNumberSequence
{
    private readonly Dictionary<DocumentSeries, long> _committed = new();
    private readonly Dictionary<DocumentSeries, long> _pending = new();

    public List<DocumentSeries> RequestedSeries { get; } = [];
    public List<CancellationToken> ReceivedTokens { get; } = [];

    public FakeDocumentNumberSequence(FakeUnitOfWork unitOfWork)
    {
        unitOfWork.OnCommitted += () =>
        {
            foreach (var (series, value) in _pending) _committed[series] = value;
            _pending.Clear();
        };
        unitOfWork.OnReset += _pending.Clear;
    }

    public long LastCommitted(DocumentSeries series) => _committed.GetValueOrDefault(series);

    public void DiscardPending() => _pending.Clear();

    public Task<long> NextAsync(DocumentSeries series, CancellationToken cancellationToken)
    {
        RequestedSeries.Add(series);
        ReceivedTokens.Add(cancellationToken);
        var next = _pending.GetValueOrDefault(series, LastCommitted(series)) + 1;
        _pending[series] = next;
        return Task.FromResult(next);
    }
}
