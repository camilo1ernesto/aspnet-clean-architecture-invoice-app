using Invoicing.Application.Invoices.ExportInvoices;

namespace Invoicing.Application;

/// <summary>
/// Read-side port for the invoice export (ADR-004 decision 2), separate from <see cref="IInvoiceRepository"/>.
/// Rows are streamed in the BR-6 order; no queryable leaves Infrastructure (PER-4).
/// </summary>
public interface IInvoiceExportReader
{
    /// <summary>Rows the export would contain: invoices at invoice level, lines at line level (BR-8).</summary>
    Task<int> CountAsync(ExportCriteria criteria, ExportLevel level, CancellationToken cancellationToken);

    IAsyncEnumerable<InvoiceExportRow> ReadInvoiceRowsAsync(ExportCriteria criteria, CancellationToken cancellationToken);

    IAsyncEnumerable<InvoiceLineExportRow> ReadLineRowsAsync(ExportCriteria criteria, CancellationToken cancellationToken);
}
