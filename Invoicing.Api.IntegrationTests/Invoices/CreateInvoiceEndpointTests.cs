using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Invoicing.Domain.Invoices;
using Invoicing.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Invoicing.Api.IntegrationTests.Invoices;

// The API uses a process-wide InMemory database seeded with customers at startup.
public class CreateInvoiceEndpointTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Valid_invoice_returns_201_with_the_new_id_and_is_persisted()
    {
        var customerId = await GetSeededCustomerIdAsync();

        var response = await PostInvoiceAsync(customerId,
            new { description = "Service", quantity = 2, unitPrice = 30m },
            new { description = "Support", quantity = 1, unitPrice = 40m });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var invoiceId = await response.Content.ReadFromJsonAsync<Guid>();
        Assert.NotEqual(Guid.Empty, invoiceId);
        Assert.Equal($"/invoices/{invoiceId}", response.Headers.Location?.OriginalString);

        var stored = await LoadInvoiceAsync(invoiceId);
        Assert.Equal(customerId, stored.Customer.Id);
        Assert.Equal(2, stored.Items.Count);
        Assert.Equal(100m, stored.TotalAmount);
        Assert.Equal(InvoiceStatus.Unpaid, stored.Status);
    }

    [Fact]
    public async Task Unknown_customer_returns_404_and_creates_nothing()
    {
        var invoicesBefore = await CountInvoicesAsync();

        var response = await PostInvoiceAsync(Guid.NewGuid(),
            new { description = "Service", quantity = 1, unitPrice = 10m });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(invoicesBefore, await CountInvoicesAsync());
    }

    [Theory]
    [InlineData("Service", 0, 10, InvoiceErrors.ItemQuantityNotPositive)]
    [InlineData("Service", 1, -1, InvoiceErrors.ItemUnitPriceNegative)]
    [InlineData(" ", 1, 10, InvoiceErrors.ItemDescriptionRequired)]
    public async Task Invalid_line_returns_422_with_code(
        string description, int quantity, decimal unitPrice, string expectedCode)
    {
        var customerId = await GetSeededCustomerIdAsync();

        var response = await PostInvoiceAsync(customerId, new { description, quantity, unitPrice });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(expectedCode, problem.RootElement.GetProperty("code").GetString());
    }

    private Task<HttpResponseMessage> PostInvoiceAsync(Guid customerId, params object[] items) =>
        _client.PostAsJsonAsync("/invoices", new { customerId, items });

    private async Task<Guid> GetSeededCustomerIdAsync()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return (await db.Customers.FirstAsync()).Id;
    }

    private async Task<int> CountInvoicesAsync()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await db.Invoices.CountAsync();
    }

    private async Task<Invoice> LoadInvoiceAsync(Guid invoiceId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await db.Invoices
            .AsNoTracking()
            .Include(i => i.Customer)
            .Include(i => i.Items)
            .SingleAsync(i => i.Id == invoiceId);
    }
}
