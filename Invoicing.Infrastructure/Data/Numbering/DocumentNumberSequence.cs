using Invoicing.Application;
using Invoicing.Domain.Numbering;
using Microsoft.EntityFrameworkCore;

namespace Invoicing.Infrastructure.Data.Numbering;

/// <summary>
/// Reserves the next value by incrementing the series' counter row in the shared DbContext, so the value
/// is saved, or discarded, together with the rest of the unit of work (ADR-005 decisions 3 and 4).
/// </summary>
internal class DocumentNumberSequence(ApplicationDbContext dbContext) : IDocumentNumberSequence
{
    public async Task<long> NextAsync(DocumentSeries series, CancellationToken cancellationToken)
    {
        // ADR-005 decision 6: on InMemory, serialise reserve-and-commit within the process.
        await dbContext.AcquireNumberingLockAsync(cancellationToken);

        var counter = await dbContext.Set<DocumentSequence>()
                          .SingleOrDefaultAsync(s => s.Series == series, cancellationToken)
                      ?? throw new InvalidOperationException($"No counter row exists for series '{series}'.");

        counter.LastValue++;
        counter.Version = Guid.NewGuid();
        return counter.LastValue;
    }
}
