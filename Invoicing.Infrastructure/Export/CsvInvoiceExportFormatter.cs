using System.Globalization;
using System.Text;
using Invoicing.Application;
using Invoicing.Application.Invoices.ExportInvoices;

namespace Invoicing.Infrastructure.Export;

/// <summary>
/// RFC 4180 CSV writer (SPEC-002 §3.4, ADR-004 decision 1): UTF-8 with BOM, CRLF, invariant culture,
/// ISO-8601 UTC dates, and formula-injection protection on text cells (SEC-5).
/// </summary>
internal class CsvInvoiceExportFormatter : IInvoiceExportFormatter
{
    internal const int FlushEvery = 500;

    internal static readonly string[] InvoiceHeader =
    [
        "InvoiceNumber", "InvoiceId", "CustomerName", "CreatedAtUtc", "SentAtUtc", "DueAtUtc", "Status",
        "Currency", "LineCount", "TotalAmount", "AmountPaid", "OutstandingBalance"
    ];

    internal static readonly string[] LineHeader =
    [
        "InvoiceNumber", "InvoiceId", "CustomerName", "CreatedAtUtc", "Status", "Currency", "LineNumber",
        "Description", "Quantity", "UnitPrice", "LineTotal"
    ];

    private static readonly char[] FormulaTriggers = ['=', '+', '-', '@', '\t', '\r'];
    private static readonly char[] QuoteTriggers = [',', '"', '\r', '\n'];

    public string Format => "csv";
    public string ContentType => "text/csv; charset=utf-8";
    public string FileExtension => "csv";

    public Task<int> WriteInvoiceRowsAsync(
        IAsyncEnumerable<InvoiceExportRow> rows, Stream output, CancellationToken cancellationToken) =>
        WriteAsync(InvoiceHeader, rows, r =>
        [
            Text(r.InvoiceNumber), Id(r.InvoiceId), Text(r.CustomerName), Date(r.CreatedAtUtc),
            Date(r.SentAtUtc), Date(r.DueAtUtc), Text(r.Status), Text(r.Currency), Number(r.LineCount),
            Money(r.TotalAmount), Money(r.AmountPaid), Money(r.OutstandingBalance)
        ], output, cancellationToken);

    public Task<int> WriteLineRowsAsync(
        IAsyncEnumerable<InvoiceLineExportRow> rows, Stream output, CancellationToken cancellationToken) =>
        WriteAsync(LineHeader, rows, r =>
        [
            Text(r.InvoiceNumber), Id(r.InvoiceId), Text(r.CustomerName), Date(r.CreatedAtUtc), Text(r.Status),
            Text(r.Currency), Number(r.LineNumber), Text(r.Description), Number(r.Quantity),
            Money(r.UnitPrice), Money(r.LineTotal)
        ], output, cancellationToken);

    private static async Task<int> WriteAsync<T>(string[] header, IAsyncEnumerable<T> rows, Func<T, string[]> cells,
        Stream output, CancellationToken cancellationToken)
    {
        await using var writer = new StreamWriter(output, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true),
            bufferSize: 16 * 1024, leaveOpen: true) { NewLine = "\r\n" };

        await writer.WriteLineAsync(string.Join(',', header).AsMemory(), cancellationToken);

        var written = 0;
        await foreach (var row in rows.WithCancellation(cancellationToken))
        {
            await writer.WriteLineAsync(string.Join(',', cells(row)).AsMemory(), cancellationToken);
            if (++written % FlushEvery == 0)
                await writer.FlushAsync(cancellationToken);
        }

        await writer.FlushAsync(cancellationToken);
        return written;
    }

    /// <summary>Free text: neutralise spreadsheet formulas, then quote per RFC 4180.</summary>
    internal static string Text(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        if (FormulaTriggers.Contains(value[0])) value = "'" + value;
        return value.IndexOfAny(QuoteTriggers) >= 0 ? $"\"{value.Replace("\"", "\"\"")}\"" : value;
    }

    private static string Id(Guid value) => value.ToString("D");

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Money(decimal value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Date(DateTime? value) =>
        value is { } d
            ? DateTime.SpecifyKind(d, DateTimeKind.Utc).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)
            : "";
}
