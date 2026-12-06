using Invoicing.Domain.Numbering;

namespace Invoicing.Infrastructure.Data.Numbering;

/// <summary>Persistence model: the last value used in one numbering series (ADR-005 decision 3).</summary>
internal class DocumentSequence
{
    public DocumentSeries Series { get; init; }
    public long LastValue { get; set; }

    /// <summary>Optimistic-concurrency token, replaced on every increment.</summary>
    public Guid Version { get; set; }
}
