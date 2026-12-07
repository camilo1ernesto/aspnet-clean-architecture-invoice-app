using System.Runtime.CompilerServices;
using Invoicing.Application.Invoices.ExportInvoices;

namespace Invoicing.Application.Tests.Fakes;

internal class FakeInvoiceExportReader : IInvoiceExportReader
{
    public int InvoiceCount { get; set; }
    public int LineCount { get; set; }
    public List<InvoiceExportRow> InvoiceRows { get; } = [];
    public List<InvoiceLineExportRow> LineRows { get; } = [];
    public ExportCriteria? LastCriteria { get; private set; }
    public ExportLevel? CountedLevel { get; private set; }
    public int ReadCalls { get; private set; }

    public Task<int> CountAsync(ExportCriteria criteria, ExportLevel level, CancellationToken cancellationToken)
    {
        LastCriteria = criteria;
        CountedLevel = level;
        return Task.FromResult(level == ExportLevel.Invoice ? InvoiceCount : LineCount);
    }

    public IAsyncEnumerable<InvoiceExportRow> ReadInvoiceRowsAsync(ExportCriteria criteria, CancellationToken ct) =>
        Stream(InvoiceRows, ct);

    public IAsyncEnumerable<InvoiceLineExportRow> ReadLineRowsAsync(ExportCriteria criteria, CancellationToken ct) =>
        Stream(LineRows, ct);

    private async IAsyncEnumerable<T> Stream<T>(IEnumerable<T> rows, [EnumeratorCancellation] CancellationToken ct)
    {
        ReadCalls++;
        foreach (var row in rows)
        {
            ct.ThrowIfCancellationRequested();
            await Task.Yield();
            yield return row;
        }
    }
}

internal class FakeInvoiceExportFormatter : IInvoiceExportFormatter
{
    public string Format => "csv";
    public string ContentType => "text/csv; charset=utf-8";
    public string FileExtension => "csv";
    public List<InvoiceExportRow> WrittenInvoiceRows { get; } = [];
    public List<InvoiceLineExportRow> WrittenLineRows { get; } = [];

    public async Task<int> WriteInvoiceRowsAsync(IAsyncEnumerable<InvoiceExportRow> rows, Stream output, CancellationToken ct)
    {
        await foreach (var row in rows.WithCancellation(ct)) WrittenInvoiceRows.Add(row);
        return WrittenInvoiceRows.Count;
    }

    public async Task<int> WriteLineRowsAsync(IAsyncEnumerable<InvoiceLineExportRow> rows, Stream output, CancellationToken ct)
    {
        await foreach (var row in rows.WithCancellation(ct)) WrittenLineRows.Add(row);
        return WrittenLineRows.Count;
    }
}
