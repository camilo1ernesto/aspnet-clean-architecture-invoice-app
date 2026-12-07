using System.Net;
using Invoicing.Api.Invoices;
using Invoicing.Application;
using Invoicing.Application.Invoices.ExportInvoices;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Invoicing.Api.IntegrationTests.Export;

// SPEC-002 criterion 18: the feature flag defaults to off.
public class InvoiceExportDisabledTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    [Fact]
    public async Task Export_returns_404_when_the_flag_is_off()
    {
        var response = await factory.CreateClient()
            .GetAsync("/invoices/export?createdFrom=2026-01-01&createdTo=2026-02-01");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}

// SPEC-002 criteria 20 and 21: the per-IP limit returns 429 and rejected attempts are audited.
public class InvoiceExportRateLimitTests(LowRateLimitExportFactory factory) : IClassFixture<LowRateLimitExportFactory>
{
    [Fact]
    public async Task Requests_over_the_limit_return_429_and_are_audited()
    {
        var client = factory.CreateClient();
        var marker = Guid.NewGuid().ToString("N");
        var url = $"/invoices/export?createdFrom=2026-01-01&createdTo=2026-02-01&customerId={Guid.NewGuid()}&marker={marker}";

        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 3; i++)
            statuses.Add((await client.GetAsync(url)).StatusCode);

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.TooManyRequests], statuses);
        var entries = factory.Logs.Audit.Where(e => e["Parameters"]?.ToString()?.Contains(marker) == true).ToList();
        Assert.Equal(3, entries.Count);
        Assert.Single(entries, e => Equals(e["Outcome"], "rate_limited"));
    }
}

// SPEC-002 criterion 20 and security review I1: failures are audited with their own outcome, and a stream that
// fails part-way is never recorded as a success.
public class InvoiceExportFailureAuditTests(ExportEnabledFactory factory) : IClassFixture<ExportEnabledFactory>
{
    [Fact]
    public async Task Failure_before_streaming_returns_500_and_audits_error()
    {
        var marker = Guid.NewGuid().ToString("N");
        using var host = WithReader(new ThrowingReader(failOnCount: true));

        var response = await host.CreateClient().GetAsync(Url(marker));

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var entry = Assert.Single(Audit(marker));
        Assert.Equal("error", entry["Outcome"]);
    }

    [Fact]
    public async Task Failure_during_streaming_is_audited_as_error_not_success()
    {
        var marker = Guid.NewGuid().ToString("N");
        using var host = WithReader(new ThrowingReader(failOnCount: false));

        try { await (await host.CreateClient().GetAsync(Url(marker))).Content.ReadAsByteArrayAsync(); }
        catch (Exception) { /* the response was already started, so the client sees a broken stream */ }

        var entry = Assert.Single(Audit(marker));
        Assert.Equal("error", entry["Outcome"]);
    }

    private static string Url(string marker) =>
        $"/invoices/export?createdFrom=2026-01-01&createdTo=2026-02-01&customerId={Guid.NewGuid()}&marker={marker}";

    private List<IReadOnlyDictionary<string, object?>> Audit(string marker) =>
        factory.Logs.Audit.Where(e => e["Parameters"]?.ToString()?.Contains(marker) == true).ToList();

    private WebApplicationFactory<Program> WithReader(IInvoiceExportReader reader) =>
        factory.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddScoped(_ => reader)));

    private sealed class ThrowingReader(bool failOnCount) : IInvoiceExportReader
    {
        public Task<int> CountAsync(ExportCriteria criteria, ExportLevel level, CancellationToken cancellationToken) =>
            failOnCount ? throw new InvalidOperationException("database unavailable") : Task.FromResult(2);

        public async IAsyncEnumerable<InvoiceExportRow> ReadInvoiceRowsAsync(ExportCriteria criteria,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            yield return new InvoiceExportRow(null, Guid.NewGuid(), "C", DateTime.UtcNow, null, null, "Unpaid", "",
                1, 1m, 0m, 1m);
            await Task.Yield();
            throw new InvalidOperationException("database unavailable");
        }

        public IAsyncEnumerable<InvoiceLineExportRow> ReadLineRowsAsync(ExportCriteria criteria,
            CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
