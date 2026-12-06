using Invoicing.Application.Invoices.ExportInvoices;

namespace Invoicing.Application;

/// <summary>Writes export rows to a stream in one file format (ADR-004 decisions 1 and 2).</summary>
public interface IInvoiceExportFormatter
{
    /// <summary>The value of the <c>format</c> parameter this formatter handles, for example <c>csv</c>.</summary>
    string Format { get; }
    string ContentType { get; }
    string FileExtension { get; }

    /// <summary>Writes the header and rows; returns the number of data rows written.</summary>
    Task<int> WriteInvoiceRowsAsync(IAsyncEnumerable<InvoiceExportRow> rows, Stream output, CancellationToken cancellationToken);

    /// <summary>Writes the header and rows; returns the number of data rows written.</summary>
    Task<int> WriteLineRowsAsync(IAsyncEnumerable<InvoiceLineExportRow> rows, Stream output, CancellationToken cancellationToken);
}
