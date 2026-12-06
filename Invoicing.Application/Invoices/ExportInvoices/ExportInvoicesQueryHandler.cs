using System.Globalization;
using System.Runtime.CompilerServices;
using Invoicing.Application.Common.Exceptions;
using Invoicing.Domain.Invoices;
using MediatR;

namespace Invoicing.Application.Invoices.ExportInvoices;

internal class ExportInvoicesQueryHandler(
    IInvoiceExportReader reader,
    IInvoiceExportFormatter formatter,
    ExportOptions exportOptions)
    : IRequestHandler<ExportInvoicesQuery, InvoiceExportResult>
{
    internal const int MaxRows = 10_000;
    internal const int MaxRangeDays = 366;

    public async Task<InvoiceExportResult> Handle(ExportInvoicesQuery request, CancellationToken cancellationToken)
    {
        var format = string.IsNullOrWhiteSpace(request.Format) ? formatter.Format : request.Format.Trim();
        if (!string.Equals(format, formatter.Format, StringComparison.OrdinalIgnoreCase))
            throw Reject(ExportErrors.UnsupportedFormat, "The requested format is not supported.");

        var level = ParseLevel(request.Level);
        var statuses = ParseStatuses(request.Statuses);
        var (from, to) = ParseRange(request.CreatedFrom, request.CreatedTo);
        var criteria = new ExportCriteria(from, to, statuses, request.CustomerId);

        // BR-8: count at the requested level before anything is written. Error messages are fixed text and never
    // echo input or the count, which would let anyone count invoices per filter (SEC-6, ADR-003 Amendment 3).
        var rowCount = await reader.CountAsync(criteria, level, cancellationToken);
        if (rowCount > MaxRows)
            throw Reject(ExportErrors.TooManyRows,
                $"The export exceeds the maximum of {MaxRows} rows. Narrow the filters.");

        var currency = exportOptions.Currency!;
        var fileName = string.Create(CultureInfo.InvariantCulture,
            $"invoices-{level.ToString().ToLowerInvariant()}-{from:yyyy-MM-dd}-{to:yyyy-MM-dd}.{formatter.FileExtension}");

        Func<Stream, CancellationToken, Task<int>> write = level == ExportLevel.Invoice
            ? (stream, ct) => formatter.WriteInvoiceRowsAsync(
                WithCurrency(reader.ReadInvoiceRowsAsync(criteria, ct), currency, ct), stream, ct)
            : (stream, ct) => formatter.WriteLineRowsAsync(
                WithCurrency(reader.ReadLineRowsAsync(criteria, ct), currency, ct), stream, ct);

        return new InvoiceExportResult(fileName, formatter.ContentType, level, rowCount, write);
    }

    private static ExportLevel ParseLevel(string? value) =>
        string.IsNullOrWhiteSpace(value) ? ExportLevel.Invoice
        : ParseName<ExportLevel>(value) ?? throw Reject(ExportErrors.InvalidFilter,
            "The level is not valid. Use 'invoice' or 'line'.");

    private static IReadOnlyCollection<InvoiceStatus> ParseStatuses(IReadOnlyList<string>? values) =>
        (values ?? [])
        .Select(v => ParseName<InvoiceStatus>(v) ?? throw Reject(ExportErrors.InvalidFilter,
            "A status filter value is not valid."))
        .Distinct()
        .ToList();

    // Names only: numeric values such as "2" are rejected.
    private static T? ParseName<T>(string value) where T : struct, Enum =>
        Enum.GetNames<T>().FirstOrDefault(n => string.Equals(n, value.Trim(), StringComparison.OrdinalIgnoreCase))
            is { } name ? Enum.Parse<T>(name) : null;

    private static (DateTime From, DateTime To) ParseRange(string? createdFrom, string? createdTo)
    {
        if (!TryParseUtc(createdFrom, out var from) || !TryParseUtc(createdTo, out var to))
            throw Reject(ExportErrors.InvalidDateRange,
                "createdFrom and createdTo are required ISO-8601 dates (UTC).");

        if (from >= to)
            throw Reject(ExportErrors.InvalidDateRange, "createdFrom must be earlier than createdTo.");

        if (to - from > TimeSpan.FromDays(MaxRangeDays))
            throw Reject(ExportErrors.RangeTooLarge, $"The date range can be at most {MaxRangeDays} days.");

        return (from, to);
    }

    private static bool TryParseUtc(string? value, out DateTime result) =>
        DateTime.TryParse(value, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out result);

    private static async IAsyncEnumerable<InvoiceExportRow> WithCurrency(
        IAsyncEnumerable<InvoiceExportRow> rows, string currency, [EnumeratorCancellation] CancellationToken ct)
    {
        await foreach (var row in rows.WithCancellation(ct))
            yield return row with { Currency = currency };
    }

    private static async IAsyncEnumerable<InvoiceLineExportRow> WithCurrency(
        IAsyncEnumerable<InvoiceLineExportRow> rows, string currency, [EnumeratorCancellation] CancellationToken ct)
    {
        await foreach (var row in rows.WithCancellation(ct))
            yield return row with { Currency = currency };
    }

    private static BusinessRuleViolationException Reject(string code, string message) => new(code, message);
}
