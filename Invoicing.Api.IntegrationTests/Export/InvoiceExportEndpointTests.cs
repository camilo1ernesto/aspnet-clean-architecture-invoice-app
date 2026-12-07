using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Invoicing.Application.Invoices.ExportInvoices;
using Invoicing.Application.Invoices.SendInvoice;
using Invoicing.Domain.Invoices;
using Invoicing.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Invoicing.Api.IntegrationTests.Export;

// SPEC-002 criteria 1-21. Each test uses its own customer, so rows from other tests never appear.
public class InvoiceExportEndpointTests(ExportEnabledFactory factory) : IClassFixture<ExportEnabledFactory>
{
    private static readonly DateTime Today = DateTime.UtcNow.Date;
    private readonly HttpClient _client = factory.CreateClient();

    private static string D(DateTime d) => d.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    private string ExportUrl(Guid? customerId, string? extra = null, DateTime? from = null, DateTime? to = null) =>
        $"/invoices/export?createdFrom={D(from ?? Today.AddDays(-30))}&createdTo={D(to ?? Today.AddDays(2))}"
        + (customerId is null ? "" : $"&customerId={customerId}")
        + (extra is null ? "" : "&" + extra);

    private async Task<List<List<string>>> ExportAsync(Guid customerId, string? extra = null)
    {
        var response = await _client.GetAsync(ExportUrl(customerId, extra));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return Csv.Parse(await response.Content.ReadAsByteArrayAsync());
    }

    // ---- Functional ----

    [Fact]
    public async Task Only_invoices_in_the_range_appear_sorted_by_creation_then_id()
    {
        var customer = await CreateCustomerAsync();
        var before = await CreateInvoiceAsync(customer, createdAt: Today.AddDays(-10));
        var atStart = await CreateInvoiceAsync(customer, createdAt: Today.AddDays(-5));
        var later = await CreateInvoiceAsync(customer, createdAt: Today.AddDays(-2));
        var earlier = await CreateInvoiceAsync(customer, createdAt: Today.AddDays(-4));
        var atEnd = await CreateInvoiceAsync(customer, createdAt: Today.AddDays(-1));

        var response = await _client.GetAsync(ExportUrl(customer, from: Today.AddDays(-5), to: Today.AddDays(-1)));
        var rows = Csv.Parse(await response.Content.ReadAsByteArrayAsync());

        Assert.Equal([atStart, earlier, later], rows.Skip(1).Select(r => Guid.Parse(r[1])));
        Assert.DoesNotContain(rows, r => r[1] == before.ToString() || r[1] == atEnd.ToString());
    }

    // BR-6 tie-break and batch paging: more than one reader batch (500) of invoices sharing CreatedAt values
    // must come out once each, ordered by CreatedAt then Id.
    [Fact]
    public async Task Rows_sharing_a_creation_time_are_ordered_by_id_across_batches()
    {
        var customer = await CreateCustomerAsync();
        var first = Today.AddDays(-3);
        var second = Today.AddDays(-2);
        var ids = await CreateManyInvoicesAsync(customer, invoices: 1_100, linesEach: 1,
            createdAt: i => i % 2 == 0 ? second : first);

        var rows = await ExportAsync(customer);
        var exported = rows.Skip(1).Select(r => Guid.Parse(r[1])).ToList();

        var expected = ids.Select((id, i) => (id, createdAt: i % 2 == 0 ? second : first))
            .OrderBy(x => x.createdAt).ThenBy(x => x.id).Select(x => x.id).ToList();
        Assert.Equal(1_100, exported.Distinct().Count());
        Assert.Equal(expected, exported);
    }

    [Fact]
    public async Task Status_and_customer_filters_combine()
    {
        var customer = await CreateCustomerAsync();
        var other = await CreateCustomerAsync();
        var unpaid = await CreateInvoiceAsync(customer);
        var sent = await CreateInvoiceAsync(customer);
        await SendAsync(sent);
        var paid = await CreateInvoiceAsync(customer, unitPrice: 10m);
        await SendAsync(paid);
        await PayAsync(paid, 10m);
        await CreateInvoiceAsync(other);

        var rows = await ExportAsync(customer, "status=Paid&status=Sent");

        Assert.Equal(new[] { sent, paid }.Order(), rows.Skip(1).Select(r => Guid.Parse(r[1])).Order());
        Assert.DoesNotContain(rows, r => r[1] == unpaid.ToString());
    }

    [Fact]
    public async Task Amounts_equal_the_domain_values_after_partial_payment()
    {
        var customer = await CreateCustomerAsync();
        var invoiceId = await CreateInvoiceAsync(customer, unitPrice: 33.33m, quantity: 3);
        await SendAsync(invoiceId);
        await PayAsync(invoiceId, 10.01m);
        var domain = await LoadInvoiceAsync(invoiceId);

        var row = (await ExportAsync(customer))[1];

        Assert.Equal(domain.TotalAmount.ToString(CultureInfo.InvariantCulture), row[9]);
        Assert.Equal(domain.AmountPaid.ToString(CultureInfo.InvariantCulture), row[10]);
        Assert.Equal(domain.OutstandingBalance.ToString(CultureInfo.InvariantCulture), row[11]);
        Assert.Equal("Sent", row[6]);
    }

    [Theory]
    [InlineData("invoice")]
    [InlineData("line")]
    public async Task No_matches_returns_only_the_header(string level)
    {
        var rows = await ExportAsync(await CreateCustomerAsync(), $"level={level}");

        Assert.Single(rows);
    }

    [Fact]
    public async Task Unsent_invoice_has_empty_number_and_dates()
    {
        var customer = await CreateCustomerAsync();
        await CreateInvoiceAsync(customer);

        var row = (await ExportAsync(customer))[1];

        Assert.Equal("", row[0]);
        Assert.Equal("", row[4]);
        Assert.Equal("", row[5]);
    }

    [Fact]
    public async Task More_than_10000_rows_at_line_level_returns_422_without_a_body()
    {
        var customer = await CreateCustomerAsync();
        await CreateManyInvoicesAsync(customer, invoices: 3_334, linesEach: 3); // 10,002 lines, 3,334 invoices

        var lineResponse = await _client.GetAsync(ExportUrl(customer, "level=line"));
        var invoiceResponse = await _client.GetAsync(ExportUrl(customer, "level=invoice"));

        await AssertProblemAsync(lineResponse, HttpStatusCode.UnprocessableEntity, ExportErrors.TooManyRows);
        Assert.Null(lineResponse.Content.Headers.ContentDisposition);
        var problemBody = await lineResponse.Content.ReadAsByteArrayAsync();
        Assert.False(Csv.HasBom(problemBody));
        Assert.DoesNotContain("InvoiceNumber", System.Text.Encoding.UTF8.GetString(problemBody));
        Assert.Equal(HttpStatusCode.OK, invoiceResponse.StatusCode);
        Assert.Equal(3_335, Csv.Parse(await invoiceResponse.Content.ReadAsByteArrayAsync()).Count);
    }

    [Theory]
    [InlineData("createdTo=2026-02-01", ExportErrors.InvalidDateRange)]
    [InlineData("createdFrom=2026-02-01&createdTo=2026-01-01", ExportErrors.InvalidDateRange)]
    [InlineData("createdFrom=2026-01-01&createdTo=2026-01-01", ExportErrors.InvalidDateRange)]
    [InlineData("createdFrom=2026-01-01&createdTo=2027-06-01", ExportErrors.RangeTooLarge)]
    [InlineData("createdFrom=2026-01-01&createdTo=2026-02-01&format=xlsx", ExportErrors.UnsupportedFormat)]
    [InlineData("createdFrom=2026-01-01&createdTo=2026-02-01&level=lines", ExportErrors.InvalidFilter)]
    [InlineData("createdFrom=2026-01-01&createdTo=2026-02-01&status=Cancelled", ExportErrors.InvalidFilter)]
    public async Task Invalid_parameters_return_422_with_code(string query, string code)
    {
        await AssertProblemAsync(await _client.GetAsync($"/invoices/export?{query}"),
            HttpStatusCode.UnprocessableEntity, code);
    }

    [Fact]
    public async Task Malformed_customer_id_returns_400()
    {
        var response = await _client.GetAsync("/invoices/export?createdFrom=2026-01-01&createdTo=2026-02-01&customerId=abc");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("abc", body);
        Assert.DoesNotContain("customerId", body);
    }

    [Fact]
    public async Task Missing_level_exports_at_invoice_level()
    {
        var customer = await CreateCustomerAsync();
        await CreateInvoiceAsync(customer, lines: 3);

        var rows = await ExportAsync(customer);

        Assert.Equal("InvoiceNumber", rows[0][0]);
        Assert.Equal(12, rows[0].Count);
        Assert.Equal(2, rows.Count);
    }

    // ---- Line level ----

    [Fact]
    public async Task Line_level_numbers_lines_in_the_order_added_with_domain_line_totals()
    {
        var customer = await CreateCustomerAsync();
        var invoiceId = await CreateInvoiceAsync(customer, lineDescriptions: ["Zeta", "Alpha", "Mu"]);
        var domain = await LoadInvoiceAsync(invoiceId);

        var rows = await ExportAsync(customer, "level=line");

        Assert.Equal(["1", "2", "3"], rows.Skip(1).Select(r => r[6]));
        Assert.Equal(["Zeta", "Alpha", "Mu"], rows.Skip(1).Select(r => r[7]));
        Assert.Equal(domain.Items.OrderBy(i => i.Position).Select(i => i.TotalPrice.ToString(CultureInfo.InvariantCulture)),
            rows.Skip(1).Select(r => r[10]));
    }

    [Fact]
    public async Task Line_rows_have_the_spec_columns_without_invoice_amounts()
    {
        var customer = await CreateCustomerAsync();
        await CreateInvoiceAsync(customer);

        var header = (await ExportAsync(customer, "level=line"))[0];

        Assert.Equal(["InvoiceNumber", "InvoiceId", "CustomerName", "CreatedAtUtc", "Status", "Currency",
            "LineNumber", "Description", "Quantity", "UnitPrice", "LineTotal"], header);
    }

    [Fact]
    public async Task Invoice_without_lines_has_no_line_rows_and_line_count_zero()
    {
        var customer = await CreateCustomerAsync();
        await CreateInvoiceAsync(customer, lines: 0);

        Assert.Single(await ExportAsync(customer, "level=line"));
        Assert.Equal("0", (await ExportAsync(customer))[1][8]);
    }

    // ---- Currency and invoice number ----

    [Fact]
    public async Task Every_row_has_the_configured_currency_and_the_assigned_number()
    {
        var customer = await CreateCustomerAsync();
        var invoiceId = await CreateInvoiceAsync(customer, lines: 2);
        var number = await SendAsync(invoiceId);

        var invoiceRows = await ExportAsync(customer);
        var lineRows = await ExportAsync(customer, "level=line");

        Assert.All(invoiceRows.Skip(1), r => Assert.Equal("EUR", r[7]));
        Assert.All(lineRows.Skip(1), r => Assert.Equal("EUR", r[5]));
        Assert.Equal(number, invoiceRows[1][0]);
        Assert.All(lineRows.Skip(1), r => Assert.Equal(number, r[0]));
    }

    [Theory]
    [InlineData("")]
    [InlineData("EURO")]
    [InlineData("eur")]
    public void Invalid_currency_stops_startup(string currency)
    {
        using var misconfigured = factory.WithWebHostBuilder(b => b.UseSetting("Export:Currency", currency));

        var ex = Assert.ThrowsAny<Exception>(() => misconfigured.CreateClient());

        Assert.Contains("Invalid export configuration", ex.ToString());
    }

    [Fact]
    public void Missing_currency_key_stops_startup()
    {
        using var misconfigured = factory.WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?> { ["Export:Currency"] = null })));

        var ex = Assert.ThrowsAny<Exception>(() => misconfigured.CreateClient());

        Assert.Contains("Invalid export configuration", ex.ToString());
    }

    // ---- Format ----

    [Fact]
    public async Task Response_headers_mark_a_non_cacheable_csv_attachment()
    {
        var response = await _client.GetAsync(
            $"/invoices/export?createdFrom=2026-01-01&createdTo=2026-02-01&level=line&customerId={Guid.NewGuid()}");

        Assert.Equal("text/csv", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("utf-8", response.Content.Headers.ContentType?.CharSet);
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal("invoices-line-2026-01-01-2026-02-01.csv", response.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
        Assert.True(response.Headers.CacheControl?.NoStore);
    }

    [Fact]
    public async Task File_has_bom_crlf_and_round_trips_tricky_text()
    {
        const string name = "Smith, \"Jr\"\r\nLtd";
        const string description = "Design, \"phase 2\"\nnotes";
        var customer = await CreateCustomerAsync(name);
        await CreateInvoiceAsync(customer, lineDescriptions: [description]);

        var body = await (await _client.GetAsync(ExportUrl(customer, "level=line"))).Content.ReadAsByteArrayAsync();
        var rows = Csv.Parse(body);

        Assert.True(Csv.HasBom(body));
        var text = System.Text.Encoding.UTF8.GetString(body);
        Assert.StartsWith("InvoiceNumber,", text.TrimStart('\uFEFF'));
        Assert.Contains(",LineTotal\r\n", text);
        Assert.Equal(name, rows[1][2]);
        Assert.Equal(description, rows[1][7]);
    }

    [Fact]
    public async Task Formatting_is_invariant_under_another_culture()
    {
        var customer = await CreateCustomerAsync();
        await CreateInvoiceAsync(customer, unitPrice: 1234.5m);
        var previous = CultureInfo.CurrentCulture;
        List<List<string>> rows;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo("de-DE");
            rows = await ExportAsync(customer);
        }
        finally
        {
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = previous;
        }

        Assert.Equal("1234.5", rows[1][9]);
        Assert.Matches(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}Z$", rows[1][3]);
    }

    // ---- Security (interim controls) ----

    [Fact]
    public async Task Formula_like_text_is_neutralised()
    {
        var customer = await CreateCustomerAsync("=HYPERLINK(\"http://x\")");
        await CreateInvoiceAsync(customer, lineDescriptions: ["@SUM(A1)", "+1", "-1"]);

        var invoiceRows = await ExportAsync(customer);
        var lineRows = await ExportAsync(customer, "level=line");

        Assert.Equal("'=HYPERLINK(\"http://x\")", invoiceRows[1][2]);
        Assert.Equal(["'@SUM(A1)", "'+1", "'-1"], lineRows.Skip(1).Select(r => r[7]));
    }

    [Fact]
    public async Task Each_attempt_writes_one_audit_entry_without_row_data()
    {
        var customer = await CreateCustomerAsync("Audited Customer");
        await CreateInvoiceAsync(customer, lineDescriptions: ["Secret line"]);
        var marker = Guid.NewGuid().ToString("N");

        await _client.GetAsync(ExportUrl(customer, $"level=invoice&format=csv&marker={marker}"));
        await _client.GetAsync($"/invoices/export?createdFrom=2026-02-01&createdTo=2026-01-01&marker={marker}");

        var entries = factory.Logs.Audit.Where(e => e["Parameters"]?.ToString()?.Contains(marker) == true).ToList();
        Assert.Equal(2, entries.Count);
        Assert.All(entries, e => Assert.Equal("anonymous", e["Actor"]));
        Assert.All(entries, e => Assert.NotNull(e["ClientIp"]));
        Assert.Equal("success", entries[0]["Outcome"]);
        Assert.Equal(1, entries[0]["RowCount"]);
        Assert.Equal(ExportErrors.InvalidDateRange, entries[1]["Outcome"]);
        Assert.DoesNotContain(factory.Logs.Entries, e => e.Message.Contains("Secret line") || e.Message.Contains("Audited Customer"));
    }

    // ---- Helpers ----

    private async Task<Guid> CreateCustomerAsync(string? name = null)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var customer = new Domain.Customers.Customer(name ?? $"Export {Guid.NewGuid():N}", "export@example.com");
        db.Customers.Add(customer);
        await db.SaveChangesAsync();
        return customer.Id;
    }

    private async Task<Guid> CreateInvoiceAsync(Guid customerId, DateTime? createdAt = null, int lines = 1,
        decimal unitPrice = 100m, int quantity = 1, string[]? lineDescriptions = null)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var customer = await db.Customers.SingleAsync(c => c.Id == customerId);
        var descriptions = lineDescriptions ?? Enumerable.Range(1, lines).Select(i => $"Line {i}").ToArray();
        var invoice = Invoice.CreateNew(customer, descriptions.Select(d => new InvoiceLine(d, quantity, unitPrice)));
        db.Invoices.Add(invoice);
        if (createdAt is { } c) db.Entry(invoice).Property(i => i.CreatedAt).CurrentValue = c;
        await db.SaveChangesAsync();
        return invoice.Id;
    }

    private async Task<List<Guid>> CreateManyInvoicesAsync(Guid customerId, int invoices, int linesEach,
        Func<int, DateTime>? createdAt = null)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var customer = await db.Customers.SingleAsync(c => c.Id == customerId);
        var ids = new List<Guid>(invoices);
        for (var i = 0; i < invoices; i++)
        {
            var invoice = Invoice.CreateNew(customer,
                Enumerable.Range(1, linesEach).Select(l => new InvoiceLine($"Line {l}", 1, 1m)));
            db.Invoices.Add(invoice);
            if (createdAt is not null) db.Entry(invoice).Property(x => x.CreatedAt).CurrentValue = createdAt(i);
            ids.Add(invoice.Id);
        }
        await db.SaveChangesAsync();
        return ids;
    }

    private async Task<string> SendAsync(Guid invoiceId)
    {
        var response = await _client.PostAsync($"/invoices/{invoiceId}/send", null);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<SendInvoiceResponse>())!.InvoiceNumber;
    }

    private async Task PayAsync(Guid invoiceId, decimal amount) =>
        (await _client.PostAsJsonAsync($"/invoices/{invoiceId}/payments",
            new { amount, reference = $"REF-{Guid.NewGuid():N}" })).EnsureSuccessStatusCode();

    private async Task<Invoice> LoadInvoiceAsync(Guid invoiceId)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Invoices.AsNoTracking()
            .Include(i => i.Items).Include(i => i.Payments).SingleAsync(i => i.Id == invoiceId);
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(code, problem.RootElement.GetProperty("code").GetString());
    }
}
