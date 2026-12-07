using System.Runtime.CompilerServices;
using Invoicing.Application;
using Invoicing.Application.Invoices.ExportInvoices;
using Invoicing.Domain.Invoices;
using Microsoft.EntityFrameworkCore;

namespace Invoicing.Infrastructure.Export;

/// <summary>
/// Streams export rows in batches of invoices, without tracking, ordered by (CreatedAt, Id) (SPEC-002 BR-6).
/// Amounts are read from the Domain's calculated properties, never recomputed (BR-5, ADR-004 decision 3).
/// </summary>
internal class InvoiceExportReader(ApplicationDbContext dbContext) : IInvoiceExportReader
{
    internal const int BatchSize = 500;

    public Task<int> CountAsync(ExportCriteria criteria, ExportLevel level, CancellationToken cancellationToken) =>
        level == ExportLevel.Invoice
            ? Filter(criteria).CountAsync(cancellationToken)
            : Filter(criteria).SelectMany(i => i.Items).CountAsync(cancellationToken);

    public async IAsyncEnumerable<InvoiceExportRow> ReadInvoiceRowsAsync(
        ExportCriteria criteria, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var invoice in ReadInvoicesAsync(criteria, cancellationToken))
        {
            var sentAt = invoice.SentAt;
            yield return new InvoiceExportRow(
                invoice.InvoiceNumber?.ToString(),
                invoice.Id,
                invoice.Customer.Name,
                invoice.CreatedAt,
                sentAt,
                sentAt is null ? null : invoice.DueAt, // BR-10: no 0001-01-01 for unsent invoices
                invoice.Status.ToString(),
                Currency: "",
                invoice.Items.Count,
                invoice.TotalAmount,
                invoice.AmountPaid,
                invoice.OutstandingBalance);
        }
    }

    public async IAsyncEnumerable<InvoiceLineExportRow> ReadLineRowsAsync(
        ExportCriteria criteria, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var invoice in ReadInvoicesAsync(criteria, cancellationToken))
        foreach (var item in invoice.Items.OrderBy(i => i.Position))
            yield return new InvoiceLineExportRow(
                invoice.InvoiceNumber?.ToString(),
                invoice.Id,
                invoice.Customer.Name,
                invoice.CreatedAt,
                invoice.Status.ToString(),
                Currency: "",
                item.Position,
                item.Description,
                item.Quantity,
                item.UnitPrice,
                item.TotalPrice);
    }

    private async IAsyncEnumerable<Invoice> ReadInvoicesAsync(
        ExportCriteria criteria, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        for (var skip = 0; ; skip += BatchSize)
        {
            var batch = await Filter(criteria)
                .OrderBy(i => i.CreatedAt).ThenBy(i => i.Id)
                .Skip(skip).Take(BatchSize)
                .Include(i => i.Customer)
                .Include(i => i.Items)
                .Include(i => i.Payments)
                .ToListAsync(cancellationToken);

            foreach (var invoice in batch)
                yield return invoice;

            if (batch.Count < BatchSize) yield break;
        }
    }

    private IQueryable<Invoice> Filter(ExportCriteria criteria)
    {
        var query = dbContext.Invoices.AsNoTracking()
            .Where(i => i.CreatedAt >= criteria.CreatedFrom && i.CreatedAt < criteria.CreatedTo);

        if (criteria.Statuses.Count > 0)
            query = query.Where(i => criteria.Statuses.Contains(i.Status));

        if (criteria.CustomerId is { } customerId)
            query = query.Where(i => i.Customer.Id == customerId);

        return query;
    }
}
