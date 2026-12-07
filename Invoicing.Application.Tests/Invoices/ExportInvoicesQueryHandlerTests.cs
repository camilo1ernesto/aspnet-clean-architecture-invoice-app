using Invoicing.Application.Common.Exceptions;
using Invoicing.Application.Invoices.ExportInvoices;
using Invoicing.Application.Tests.Fakes;
using Invoicing.Domain.Invoices;

namespace Invoicing.Application.Tests.Invoices;

public class ExportInvoicesQueryHandlerTests
{
    private const string From = "2026-01-01";
    private const string To = "2026-02-01";

    private readonly FakeInvoiceExportReader _reader = new();
    private readonly FakeInvoiceExportFormatter _formatter = new();
    private readonly ExportInvoicesQueryHandler _handler;

    public ExportInvoicesQueryHandlerTests() =>
        _handler = new ExportInvoicesQueryHandler(_reader, _formatter, new ExportOptions { Currency = "EUR" });

    private static ExportInvoicesQuery Query(string? level = null, string? format = null, string[]? statuses = null,
        Guid? customerId = null, string? from = From, string? to = To) =>
        new(level, format, statuses, customerId, from, to);

    private Task<InvoiceExportResult> Handle(ExportInvoicesQuery query) => _handler.Handle(query, CancellationToken.None);

    private async Task AssertRejected(ExportInvoicesQuery query, string code)
    {
        var ex = await Assert.ThrowsAsync<BusinessRuleViolationException>(() => Handle(query));
        Assert.Equal(code, ex.Code);
        Assert.Equal(0, _reader.ReadCalls);
    }

    [Fact]
    public async Task Defaults_to_invoice_level_and_csv()
    {
        var result = await Handle(Query());

        Assert.Equal(ExportLevel.Invoice, result.Level);
        Assert.Equal(ExportLevel.Invoice, _reader.CountedLevel);
        Assert.Equal("invoices-invoice-2026-01-01-2026-02-01.csv", result.FileName);
        Assert.Equal("text/csv; charset=utf-8", result.ContentType);
    }

    [Fact]
    public async Task Passes_validated_criteria_to_the_reader()
    {
        var customerId = Guid.NewGuid();

        await Handle(Query(level: "LINE", statuses: ["paid", "Sent", "Paid"], customerId: customerId,
            from: "2026-01-01T10:00:00Z", to: "2026-01-02"));

        var criteria = _reader.LastCriteria!;
        Assert.Equal(new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc), criteria.CreatedFrom);
        Assert.Equal(DateTimeKind.Utc, criteria.CreatedTo.Kind);
        Assert.Equal([InvoiceStatus.Paid, InvoiceStatus.Sent], criteria.Statuses);
        Assert.Equal(customerId, criteria.CustomerId);
        Assert.Equal(ExportLevel.Line, _reader.CountedLevel);
    }

    [Theory]
    [InlineData(null, To)]
    [InlineData(From, null)]
    [InlineData("not-a-date", To)]
    [InlineData(To, From)]
    [InlineData(From, From)]
    public async Task Invalid_date_range_is_rejected(string? from, string? to) =>
        await AssertRejected(Query(from: from, to: to), ExportErrors.InvalidDateRange);

    [Fact]
    public async Task Range_of_exactly_366_days_is_allowed()
    {
        await Handle(Query(from: "2026-01-01", to: "2027-01-02"));
    }

    [Fact]
    public async Task Range_over_366_days_is_rejected() =>
        await AssertRejected(Query(from: "2026-01-01", to: "2027-01-02T00:00:01Z"), ExportErrors.RangeTooLarge);

    [Theory]
    [InlineData("level", "lines")]
    [InlineData("status", "Cancelled")]
    [InlineData("status", "1")]
    public async Task Unknown_level_or_status_is_rejected(string parameter, string value) =>
        await AssertRejected(
            parameter == "level" ? Query(level: value) : Query(statuses: [value]),
            ExportErrors.InvalidFilter);

    [Fact]
    public async Task Unknown_format_is_rejected() =>
        await AssertRejected(Query(format: "xlsx"), ExportErrors.UnsupportedFormat);

    [Theory]
    [InlineData("invoice", 10_000, true)]
    [InlineData("invoice", 10_001, false)]
    [InlineData("line", 10_000, true)]
    [InlineData("line", 10_001, false)]
    public async Task Row_cap_applies_at_the_requested_level(string level, int rows, bool allowed)
    {
        // The other level is far over the cap, proving only the requested level counts.
        _reader.InvoiceCount = level == "invoice" ? rows : 50_000;
        _reader.LineCount = level == "line" ? rows : 50_000;

        if (allowed)
            Assert.Equal(rows, (await Handle(Query(level: level))).RowCount);
        else
            await AssertRejected(Query(level: level), ExportErrors.TooManyRows);
    }

    // SEC-6: messages are fixed text; they never reflect input or reveal the matching row count.
    [Fact]
    public async Task Rejection_messages_do_not_echo_input_or_the_row_count()
    {
        _reader.InvoiceCount = 12_345;
        var messages = new List<string>();
        foreach (var query in new[] { Query(format: "<script>"), Query(level: "<script>"),
                     Query(statuses: ["<script>"]), Query() })
            messages.Add((await Assert.ThrowsAsync<BusinessRuleViolationException>(() => Handle(query))).Message);

        Assert.All(messages, m => Assert.DoesNotContain("<script>", m));
        Assert.DoesNotContain("12345", messages[3]);
        Assert.DoesNotContain("12,345", messages[3]);
    }

    [Fact]
    public async Task Rows_are_not_read_until_the_result_is_written()
    {
        _reader.InvoiceRows.Add(InvoiceRow());

        var result = await Handle(Query());
        Assert.Equal(0, _reader.ReadCalls);

        await result.WriteToAsync(Stream.Null, CancellationToken.None);
        Assert.Equal(1, _reader.ReadCalls);
    }

    [Fact]
    public async Task Writes_invoice_rows_with_the_configured_currency()
    {
        _reader.InvoiceRows.Add(InvoiceRow());

        var result = await Handle(Query());
        var written = await result.WriteToAsync(Stream.Null, CancellationToken.None);

        Assert.Equal(1, written);
        Assert.Equal("EUR", Assert.Single(_formatter.WrittenInvoiceRows).Currency);
        Assert.Empty(_formatter.WrittenLineRows);
    }

    [Fact]
    public async Task Writes_line_rows_at_line_level()
    {
        _reader.LineRows.Add(new InvoiceLineExportRow(null, Guid.NewGuid(), "C", DateTime.UtcNow, "Unpaid", "",
            1, "Service", 1, 10m, 10m));

        var result = await Handle(Query(level: "line"));
        await result.WriteToAsync(Stream.Null, CancellationToken.None);

        Assert.Equal(ExportLevel.Line, result.Level);
        Assert.Equal("EUR", Assert.Single(_formatter.WrittenLineRows).Currency);
        Assert.Empty(_formatter.WrittenInvoiceRows);
    }

    private static InvoiceExportRow InvoiceRow() =>
        new(null, Guid.NewGuid(), "C", DateTime.UtcNow, null, null, "Unpaid", "", 1, 10m, 0m, 10m);
}
