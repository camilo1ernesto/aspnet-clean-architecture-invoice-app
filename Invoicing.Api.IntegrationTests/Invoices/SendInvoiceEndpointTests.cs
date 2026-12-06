using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Invoicing.Application;
using Invoicing.Application.Common.Exceptions;
using Invoicing.Application.Invoices.GetInvoices;
using Invoicing.Application.Invoices.SendInvoice;
using Invoicing.Domain.Invoices;
using Invoicing.Domain.Numbering;
using Invoicing.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Invoicing.Api.IntegrationTests.Invoices;

// SPEC-003. Tests run serially (AssemblyInfo.cs), so counter values read here are not moved by other classes.
public class SendInvoiceEndpointTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Send_returns_200_with_next_number_and_persists_it()
    {
        var invoiceId = await CreateInvoiceAsync();
        var expected = DocumentNumber.Create("INV", await LastCounterValueAsync() + 1).ToString();

        var response = await SendAsync(invoiceId);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<SendInvoiceResponse>();
        Assert.NotNull(body);
        Assert.Equal(invoiceId, body.Id);
        Assert.Equal(expected, body.InvoiceNumber);
        Assert.Matches(new Regex("^INV-[0-9]{6,}$"), body.InvoiceNumber);
        Assert.Equal(body.SentAt.AddMonths(1), body.DueAt);

        var stored = await LoadInvoiceAsync(invoiceId);
        Assert.Equal(expected, stored.InvoiceNumber?.ToString());
        Assert.Equal(InvoiceStatus.Sent, stored.Status);
        Assert.Equal(body.SentAt, stored.SentAt);
    }

    [Fact]
    public async Task Consecutive_sends_get_consecutive_numbers()
    {
        var first = await SendAndReadAsync(await CreateInvoiceAsync());
        var second = await SendAndReadAsync(await CreateInvoiceAsync());

        Assert.Equal(first.Sequence + 1, second.Sequence);
    }

    [Fact]
    public async Task Sending_twice_returns_422_and_consumes_no_number()
    {
        var invoiceId = await CreateInvoiceAsync();
        var number = await SendAndReadAsync(invoiceId);

        var response = await SendAsync(invoiceId);

        await AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, InvoiceErrors.InvoiceAlreadySent);
        Assert.Equal(number.Sequence, await LastCounterValueAsync());
        Assert.Equal(number, (await LoadInvoiceAsync(invoiceId)).InvoiceNumber);
        Assert.Equal(number.Sequence + 1, (await SendAndReadAsync(await CreateInvoiceAsync())).Sequence);
    }

    [Fact]
    public async Task Unknown_invoice_returns_404_and_consumes_no_number()
    {
        var before = await LastCounterValueAsync();

        var response = await SendAsync(Guid.NewGuid());

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(before, await LastCounterValueAsync());
    }

    [Fact]
    public async Task Concurrent_sends_of_different_invoices_get_unique_gap_free_numbers()
    {
        var invoiceIds = new List<Guid>();
        for (var i = 0; i < 100; i++) invoiceIds.Add(await CreateInvoiceAsync());
        var before = await LastCounterValueAsync();

        // SPEC-003 criterion 10: 100 concurrent sends; SendAndReadAsync asserts every response is 200.
        var numbers = await Task.WhenAll(invoiceIds.Select(SendAndReadAsync));

        Assert.Equal(
            Enumerable.Range(1, invoiceIds.Count).Select(i => before + i),
            numbers.Select(n => n.Sequence).Order());
        Assert.Equal(before + invoiceIds.Count, await LastCounterValueAsync());
    }

    [Fact]
    public async Task Concurrent_sends_of_the_same_invoice_succeed_once_and_consume_one_number()
    {
        var invoiceId = await CreateInvoiceAsync();
        var before = await LastCounterValueAsync();

        var responses = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => SendAsync(invoiceId)));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        foreach (var rejected in responses.Where(r => r.StatusCode != HttpStatusCode.OK))
            await AssertProblemAsync(rejected, HttpStatusCode.UnprocessableEntity, InvoiceErrors.InvoiceAlreadySent);
        Assert.Equal(before + 1, await LastCounterValueAsync());
        Assert.Equal(before + 1, (await LoadInvoiceAsync(invoiceId)).InvoiceNumber?.Sequence);
    }

    [Fact]
    public async Task Invoice_list_shows_number_once_sent_and_null_before()
    {
        var unsentId = await CreateInvoiceAsync();
        var sentId = await CreateInvoiceAsync();
        var number = await SendAndReadAsync(sentId);

        var invoices = await _client.GetFromJsonAsync<List<InvoiceResponse>>("/invoices");

        Assert.NotNull(invoices);
        Assert.Null(invoices.Single(i => i.Id == unsentId).InvoiceNumber);
        Assert.Equal(number.ToString(), invoices.Single(i => i.Id == sentId).InvoiceNumber);
    }

    // SPEC-003 criterion 15: the number is assigned by the server only.
    [Fact]
    public async Task Client_supplied_number_is_ignored()
    {
        var invoiceId = await CreateInvoiceAsync();
        var expected = DocumentNumber.Create("INV", await LastCounterValueAsync() + 1);
        const string forged = "INV-999999";

        var response = await _client.PostAsJsonAsync(
            $"/invoices/{invoiceId}/send?invoiceNumber={forged}", new { invoiceNumber = forged });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<SendInvoiceResponse>();
        Assert.Equal(expected.ToString(), body!.InvoiceNumber);
        Assert.Equal(expected, (await LoadInvoiceAsync(invoiceId)).InvoiceNumber);
        Assert.NotEqual(forged, body.InvoiceNumber);
    }

    // SPEC-003 criterion 12 at the API boundary (ADR-003): exhausted retries become a 409.
    [Fact]
    public async Task Exhausted_concurrency_retries_return_409_and_leave_the_invoice_unsent()
    {
        using var conflicting = factory.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
            services.AddScoped<IUnitOfWork>(sp =>
                new AlwaysConflictingUnitOfWork(sp.GetRequiredService<ApplicationDbContext>()))));
        var invoiceId = await CreateInvoiceAsync();
        var before = await LastCounterValueAsync();

        var response = await conflicting.CreateClient().PostAsync($"/invoices/{invoiceId}/send", null);

        await AssertProblemAsync(response, HttpStatusCode.Conflict, InvoiceErrors.NumberConcurrencyConflict);
        var stored = await LoadInvoiceAsync(invoiceId);
        Assert.Equal(InvoiceStatus.Unpaid, stored.Status);
        Assert.Null(stored.InvoiceNumber);
        Assert.Equal(before, await LastCounterValueAsync());
    }

    private sealed class AlwaysConflictingUnitOfWork(ApplicationDbContext dbContext) : IUnitOfWork
    {
        public Task CommitAsync(CancellationToken cancellationToken) => throw new ConcurrencyConflictException();
        public void Reset() => dbContext.Reset();
    }

    private Task<HttpResponseMessage> SendAsync(Guid invoiceId) =>
        _client.PostAsync($"/invoices/{invoiceId}/send", null);

    private async Task<DocumentNumber> SendAndReadAsync(Guid invoiceId)
    {
        var response = await SendAsync(invoiceId);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<SendInvoiceResponse>();
        return DocumentNumber.Parse(body!.InvoiceNumber);
    }

    private async Task<Guid> CreateInvoiceAsync()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var invoice = Invoice.CreateNew(await db.Customers.FirstAsync(), [new InvoiceLine("Service", 1, 100m)]);
        db.Invoices.Add(invoice);
        await db.SaveChangesAsync();
        return invoice.Id;
    }

    private async Task<long> LastCounterValueAsync() =>
        await NumberingTestData.LastCounterValueAsync(factory.Services, DocumentSeries.Invoice);

    private async Task<Invoice> LoadInvoiceAsync(Guid invoiceId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await db.Invoices.AsNoTracking().SingleAsync(i => i.Id == invoiceId);
    }

    private static async Task AssertProblemAsync(
        HttpResponseMessage response, HttpStatusCode expectedStatus, string expectedCode)
    {
        Assert.Equal(expectedStatus, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(expectedCode, problem.RootElement.GetProperty("code").GetString());
    }
}
