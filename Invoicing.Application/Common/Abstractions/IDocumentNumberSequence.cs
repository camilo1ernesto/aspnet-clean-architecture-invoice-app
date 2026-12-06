using Invoicing.Domain.Numbering;

namespace Invoicing.Application;

/// <summary>
/// Reserves the next value of a numbering series (ADR-005 decision 3). The reservation is part of the
/// current unit of work: the value is consumed only if <see cref="IUnitOfWork.CommitAsync"/> succeeds.
/// </summary>
public interface IDocumentNumberSequence
{
    Task<long> NextAsync(DocumentSeries series, CancellationToken cancellationToken);
}
