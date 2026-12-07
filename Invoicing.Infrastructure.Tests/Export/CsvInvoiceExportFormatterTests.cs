using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using Invoicing.Application.Invoices.ExportInvoices;
using Invoicing.Infrastructure.Export;

namespace Invoicing.Infrastructure.Tests.Export;

public class CsvInvoiceExportFormatterTests
{
    private static readonly Guid InvoiceId = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private static readonly DateTime Created = new(2026, 1, 15, 9, 5, 7, DateTimeKind.Utc);

    private readonly CsvInvoiceExportFormatter _formatter = new();

    private static InvoiceExportRow InvoiceRow(string customer = "Acme", DateTime? sentAt = null, string? number = null) =>
        new(number, InvoiceId, customer, Created, sentAt, sentAt?.AddMonths(1), "Sent", "EUR", 2, 1234.50m, 34.5m, 1200m);

    private static InvoiceLineExportRow LineRow(string description = "Service") =>
        new("INV-000001", InvoiceId, "Acme", Created, "Sent", "EUR", 1, description, 3, 0.10m, 0.30m);

    private async Task<byte[]> WriteInvoicesAsync(params InvoiceExportRow[] rows)
    {
        using var stream = new MemoryStream();
        await _formatter.WriteInvoiceRowsAsync(ToAsync(rows), stream, CancellationToken.None);
        return stream.ToArray();
    }

    private async Task<byte[]> WriteLinesAsync(params InvoiceLineExportRow[] rows)
    {
        using var stream = new MemoryStream();
        await _formatter.WriteLineRowsAsync(ToAsync(rows), stream, CancellationToken.None);
        return stream.ToArray();
    }

    private static string Text(byte[] bytes) => Encoding.UTF8.GetString(bytes.AsSpan(3));

    [Fact]
    public async Task Starts_with_utf8_bom_and_uses_crlf()
    {
        var bytes = await WriteInvoicesAsync(InvoiceRow());

        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes[..3]);
        var text = Text(bytes);
        Assert.EndsWith("\r\n", text);
        Assert.DoesNotContain("\n", text.Replace("\r\n", ""));
    }

    [Fact]
    public async Task Invoice_header_has_the_spec_columns_in_order()
    {
        var header = Text(await WriteInvoicesAsync()).Split("\r\n")[0];

        Assert.Equal("InvoiceNumber,InvoiceId,CustomerName,CreatedAtUtc,SentAtUtc,DueAtUtc,Status,Currency,"
                     + "LineCount,TotalAmount,AmountPaid,OutstandingBalance", header);
    }

    [Fact]
    public async Task Line_header_has_the_spec_columns_in_order_without_invoice_amounts()
    {
        var header = Text(await WriteLinesAsync()).Split("\r\n")[0];

        Assert.Equal("InvoiceNumber,InvoiceId,CustomerName,CreatedAtUtc,Status,Currency,LineNumber,"
                     + "Description,Quantity,UnitPrice,LineTotal", header);
    }

    [Fact]
    public async Task No_rows_writes_only_the_header()
    {
        Assert.Equal(1, Text(await WriteInvoicesAsync()).Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length);
    }

    [Fact]
    public async Task Invoice_row_uses_iso_utc_dates_and_invariant_amounts()
    {
        var row = Text(await WriteInvoicesAsync(InvoiceRow(sentAt: Created.AddDays(1), number: "INV-000042")))
            .Split("\r\n")[1];

        Assert.Equal("INV-000042,11111111-2222-3333-4444-555555555555,Acme,2026-01-15T09:05:07Z,"
                     + "2026-01-16T09:05:07Z,2026-02-16T09:05:07Z,Sent,EUR,2,1234.50,34.5,1200", row);
    }

    [Fact]
    public async Task Unsent_invoice_has_empty_number_and_dates()
    {
        var cells = Text(await WriteInvoicesAsync(InvoiceRow())).Split("\r\n")[1].Split(',');

        Assert.Equal("", cells[0]);
        Assert.Equal("", cells[4]);
        Assert.Equal("", cells[5]);
    }

    [Fact]
    public async Task Line_row_has_quantity_and_amounts()
    {
        var row = Text(await WriteLinesAsync(LineRow())).Split("\r\n")[1];

        Assert.Equal("INV-000001,11111111-2222-3333-4444-555555555555,Acme,2026-01-15T09:05:07Z,Sent,EUR,"
                     + "1,Service,3,0.10,0.30", row);
    }

    [Fact]
    public async Task Output_is_the_same_under_another_culture()
    {
        var invariant = await WriteInvoicesAsync(InvoiceRow(sentAt: Created));
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo("de-DE");
            Assert.Equal(invariant, await WriteInvoicesAsync(InvoiceRow(sentAt: Created)));
        }
        finally
        {
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = previous;
        }
    }

    [Theory]
    [InlineData("Smith, Jones", "\"Smith, Jones\"")]
    [InlineData("The \"Best\" Ltd", "\"The \"\"Best\"\" Ltd\"")]
    [InlineData("Line1\nLine2", "\"Line1\nLine2\"")]
    [InlineData("Line1\r\nLine2", "\"Line1\r\nLine2\"")]
    [InlineData("Plain", "Plain")]
    [InlineData("", "")]
    public void Text_cells_are_quoted_per_rfc_4180(string value, string expected) =>
        Assert.Equal(expected, CsvInvoiceExportFormatter.Text(value));

    [Theory]
    [InlineData("=HYPERLINK(\"http://x\")", "\"'=HYPERLINK(\"\"http://x\"\")\"")]
    [InlineData("+1+1", "'+1+1")]
    [InlineData("-2", "'-2")]
    [InlineData("@SUM(A1)", "'@SUM(A1)")]
    [InlineData("\tTab", "'\tTab")]
    [InlineData("\rCR", "\"'\rCR\"")]
    [InlineData("a=b", "a=b")]
    public void Formula_triggers_get_a_leading_apostrophe(string value, string expected) =>
        Assert.Equal(expected, CsvInvoiceExportFormatter.Text(value));

    [Fact]
    public async Task Tricky_values_round_trip_through_an_rfc_4180_parser()
    {
        const string customer = "Smith, \"Jr\"\r\nLtd";
        const string description = "Design, \"phase 2\"\nnotes";

        var invoiceRecords = ParseCsv(Text(await WriteInvoicesAsync(InvoiceRow(customer))));
        var lineRecords = ParseCsv(Text(await WriteLinesAsync(LineRow(description))));

        Assert.Equal(customer, invoiceRecords[1][2]);
        Assert.Equal(12, invoiceRecords[1].Count);
        Assert.Equal(description, lineRecords[1][7]);
        Assert.Equal(11, lineRecords[1].Count);
    }

    [Fact]
    public async Task Returns_the_number_of_data_rows_written()
    {
        using var stream = new MemoryStream();

        Assert.Equal(2, await _formatter.WriteInvoiceRowsAsync(ToAsync([InvoiceRow(), InvoiceRow()]), stream, CancellationToken.None));
        Assert.Equal(0, await _formatter.WriteLineRowsAsync(ToAsync<InvoiceLineExportRow>([]), new MemoryStream(), CancellationToken.None));
    }

    [Fact]
    public async Task Leaves_the_output_stream_open()
    {
        using var stream = new MemoryStream();
        await _formatter.WriteInvoiceRowsAsync(ToAsync([InvoiceRow()]), stream, CancellationToken.None);

        Assert.True(stream.CanWrite);
    }

    [Fact]
    public async Task Cancellation_stops_the_write()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            _formatter.WriteInvoiceRowsAsync(ToAsync([InvoiceRow()]), new MemoryStream(), cts.Token));
    }

    private static async IAsyncEnumerable<T> ToAsync<T>(IEnumerable<T> rows, [EnumeratorCancellation] CancellationToken ct = default)
    {
        foreach (var row in rows)
        {
            ct.ThrowIfCancellationRequested();
            await Task.Yield();
            yield return row;
        }
    }

    // Minimal RFC 4180 reader, independent of the writer under test.
    internal static List<List<string>> ParseCsv(string text)
    {
        var records = new List<List<string>>();
        var record = new List<string>();
        var field = new StringBuilder();
        var inQuotes = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (inQuotes)
            {
                if (c == '"' && i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                else if (c == '"') inQuotes = false;
                else field.Append(c);
            }
            else if (c == '"') inQuotes = true;
            else if (c == ',') { record.Add(field.ToString()); field.Clear(); }
            else if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
            {
                record.Add(field.ToString()); field.Clear();
                records.Add(record); record = [];
                i++;
            }
            else field.Append(c);
        }
        if (field.Length > 0 || record.Count > 0) { record.Add(field.ToString()); records.Add(record); }
        return records;
    }
}
