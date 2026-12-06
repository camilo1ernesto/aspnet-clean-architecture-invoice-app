using Invoicing.Api.IntegrationTests.Invoices;
using Invoicing.Application;
using Invoicing.Application.Common.Numbering;
using Invoicing.Application.Invoices.SendInvoice;
using MediatR;
using Invoicing.Domain.Invoices;
using Invoicing.Domain.Numbering;
using Invoicing.Infrastructure;
using Invoicing.Infrastructure.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Invoicing.Api.IntegrationTests.Infrastructure;

public class NumberingInfrastructureTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    // SPEC-003 criterion 8.
    [Fact]
    public async Task Credit_note_series_has_its_own_counter()
    {
        var invoiceBefore = await NumberingTestData.LastCounterValueAsync(factory.Services, DocumentSeries.Invoice);
        var creditBefore = await NumberingTestData.LastCounterValueAsync(factory.Services, DocumentSeries.CreditNote);

        using (var scope = factory.Services.CreateScope())
        {
            var sequence = scope.ServiceProvider.GetRequiredService<IDocumentNumberSequence>();
            Assert.Equal(creditBefore + 1, await sequence.NextAsync(DocumentSeries.CreditNote, CancellationToken.None));
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().CommitAsync(CancellationToken.None);
        }

        Assert.Equal(creditBefore + 1, await NumberingTestData.LastCounterValueAsync(factory.Services, DocumentSeries.CreditNote));
        Assert.Equal(invoiceBefore, await NumberingTestData.LastCounterValueAsync(factory.Services, DocumentSeries.Invoice));
    }

    [Fact]
    public async Task Reserved_number_is_not_consumed_without_a_commit()
    {
        var before = await NumberingTestData.LastCounterValueAsync(factory.Services, DocumentSeries.Invoice);

        using (var scope = factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<IDocumentNumberSequence>()
                .NextAsync(DocumentSeries.Invoice, CancellationToken.None);

        Assert.Equal(before, await NumberingTestData.LastCounterValueAsync(factory.Services, DocumentSeries.Invoice));
    }

    // SPEC-003 criterion 7, SEC-7.
    [Theory]
    [InlineData("Numbering:InvoicePrefix", "")]
    [InlineData("Numbering:InvoicePrefix", "TOOLONGPREFIX")]
    [InlineData("Numbering:InvoicePrefix", "in-v")]
    [InlineData("Numbering:CreditNotePrefix", "INV")]
    public void Invalid_prefix_configuration_stops_startup(string key, string value)
    {
        using var misconfigured = factory.WithWebHostBuilder(b => b.UseSetting(key, value));

        var ex = Assert.ThrowsAny<Exception>(() => misconfigured.CreateClient());

        Assert.Contains("Invalid numbering configuration", ex.ToString());
    }

    // SPEC-003 criterion 6.
    [Fact]
    public async Task Configured_prefix_applies_to_new_numbers_only()
    {
        using var fac = factory.WithWebHostBuilder(b => b.UseSetting("Numbering:InvoicePrefix", "FAC"));
        var client = fac.CreateClient();
        Guid invoiceId;
        using (var scope = fac.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var invoice = Invoice.CreateNew(await db.Customers.FirstAsync(), [new InvoiceLine("Service", 1, 10m)]);
            db.Invoices.Add(invoice);
            await db.SaveChangesAsync();
            invoiceId = invoice.Id;
        }
        var before = await NumberingTestData.LastCounterValueAsync(fac.Services, DocumentSeries.Invoice);

        (await client.PostAsync($"/invoices/{invoiceId}/send", null)).EnsureSuccessStatusCode();

        using var check = fac.Services.CreateScope();
        var stored = await check.ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .Invoices.AsNoTracking().SingleAsync(i => i.Id == invoiceId);
        Assert.Equal(DocumentNumber.Create("FAC", before + 1), stored.InvoiceNumber);
    }

    // SPEC-003 criterion 16, BR-11. Uses its own database so the starting counter is known.
    [Fact]
    public async Task Retrofit_numbers_issued_invoices_in_issue_order_and_is_idempotent()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"Retrofit-{Guid.NewGuid()}").Options;
        var t0 = new DateTime(2025, 6, 1, 0, 0, 0, DateTimeKind.Utc);
        Guid paidLater, sentEarly, overdueNoSendTime, unpaid, tieA, tieB;

        await using (var db = new ApplicationDbContext(options))
        {
            db.Database.EnsureCreated();
            var customer = new Domain.Customers.Customer("Retro", "retro@example.com");
            db.Customers.Add(customer);
            paidLater = AddLegacy(db, customer, InvoiceStatus.Paid, sentAt: t0.AddDays(5), createdAt: t0);
            sentEarly = AddLegacy(db, customer, InvoiceStatus.Sent, sentAt: t0.AddDays(1), createdAt: t0.AddDays(1));
            overdueNoSendTime = AddLegacy(db, customer, InvoiceStatus.Overdue, sentAt: null, createdAt: t0.AddDays(3));
            unpaid = AddLegacy(db, customer, InvoiceStatus.Unpaid, sentAt: null, createdAt: t0);
            // Same send and creation time: the Id breaks the tie.
            var tie1 = AddLegacy(db, customer, InvoiceStatus.Sent, sentAt: t0.AddDays(10), createdAt: t0.AddDays(10));
            var tie2 = AddLegacy(db, customer, InvoiceStatus.Sent, sentAt: t0.AddDays(10), createdAt: t0.AddDays(10));
            (tieA, tieB) = tie1.CompareTo(tie2) < 0 ? (tie1, tie2) : (tie2, tie1);
            await db.SaveChangesAsync();
        }

        await using (var db = new ApplicationDbContext(options))
            DbInitializer.Initialize(db, new NumberingOptions());

        var afterFirstRun = await SnapshotAsync(options);
        Assert.Equal("INV-000001", afterFirstRun.Numbers[sentEarly]);
        Assert.Equal("INV-000002", afterFirstRun.Numbers[overdueNoSendTime]);
        Assert.Equal("INV-000003", afterFirstRun.Numbers[paidLater]);
        Assert.Equal("INV-000004", afterFirstRun.Numbers[tieA]);
        Assert.Equal("INV-000005", afterFirstRun.Numbers[tieB]);
        Assert.Null(afterFirstRun.Numbers[unpaid]);
        Assert.Equal(5, afterFirstRun.Counter);

        // SPEC-003 criterion 17: a second run changes nothing.
        await using (var db = new ApplicationDbContext(options))
            DbInitializer.Initialize(db, new NumberingOptions());
        var afterSecondRun = await SnapshotAsync(options);
        Assert.Equal(afterFirstRun.Numbers, afterSecondRun.Numbers);
        Assert.Equal(afterFirstRun.Counter, afterSecondRun.Counter);

        // Criterion 16: the next send continues the sequence through the real send path.
        await using var provider = BuildServices(options);
        using (var scope = provider.CreateScope())
        {
            var sent = await scope.ServiceProvider.GetRequiredService<IMediator>()
                .Send(new SendInvoiceCommand(unpaid));
            Assert.Equal("INV-000006", sent.InvoiceNumber);
        }
    }

    private static async Task<(Dictionary<Guid, string?> Numbers, long Counter)> SnapshotAsync(
        DbContextOptions<ApplicationDbContext> options)
    {
        await using var db = new ApplicationDbContext(options);
        var numbers = await db.Invoices.AsNoTracking().ToDictionaryAsync(i => i.Id, i => i.InvoiceNumber?.ToString());
        return (numbers, await NumberingTestData.LastCounterValueAsync(db, DocumentSeries.Invoice));
    }

    // The production registrations, pointed at this test's own database.
    private static ServiceProvider BuildServices(DbContextOptions<ApplicationDbContext> options)
    {
        var services = new ServiceCollection();
        services.AddApplication();
        services.AddInfrastructure();
        services.AddSingleton(options);
        services.AddSingleton(new NumberingOptions());
        return services.BuildServiceProvider();
    }

    private static Guid AddLegacy(ApplicationDbContext db, Domain.Customers.Customer customer, InvoiceStatus status,
        DateTime? sentAt, DateTime createdAt)
    {
        var invoice = Invoice.CreateNew(customer, [new InvoiceLine("Legacy", 1, 10m)]);
        db.Invoices.Add(invoice);
        // Invoices issued before numbering existed cannot be built through today's Domain API.
        var entry = db.Entry(invoice);
        entry.Property(i => i.Status).CurrentValue = status;
        entry.Property(i => i.SentAt).CurrentValue = sentAt;
        entry.Property(i => i.CreatedAt).CurrentValue = createdAt;
        return invoice.Id;
    }
}
