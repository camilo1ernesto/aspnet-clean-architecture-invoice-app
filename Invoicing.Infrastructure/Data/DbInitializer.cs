using Invoicing.Application.Common.Numbering;
using Invoicing.Domain.Customers;
using Invoicing.Domain.Invoices;
using Invoicing.Domain.Numbering;
using Invoicing.Infrastructure.Data.Numbering;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Invoicing.Infrastructure.Data;

public static class DbInitializer
{
    public static void Initialize(
        ApplicationDbContext applicationDbContext, NumberingOptions numberingOptions, ILogger? logger = null)
    {
        applicationDbContext.Database.EnsureCreated();

        // Runs before seeding and before requests are accepted (SPEC-003 BR-11, ADR-005 decision 8).
        RetrofitInvoiceNumbers(applicationDbContext, numberingOptions, logger ?? NullLogger.Instance);

        var customers = applicationDbContext.Set<Customer>().ToList();
        if (customers.Count != 0) return;

        applicationDbContext.AddRange(
            new Customer("John Doe", "johndoe@example.com"),
            new Customer("Jane Smith", "janesmith@example.com"));

        applicationDbContext.SaveChanges();
    }

    /// <summary>
    /// Numbers issued invoices that have none, in issue order, and moves the invoice counter past them.
    /// Idempotent. One save, so all-or-nothing on InMemory; a relational provider must batch inside a
    /// transaction (ADR-005 amendment C7).
    /// </summary>
    private static void RetrofitInvoiceNumbers(
        ApplicationDbContext db, NumberingOptions numberingOptions, ILogger logger)
    {
        var unnumbered = db.Invoices
            .Where(i => i.Status != InvoiceStatus.Unpaid)
            .AsEnumerable()
            .Where(i => i.InvoiceNumber is null)
            .OrderBy(i => i.SentAt ?? i.CreatedAt)
            .ThenBy(i => i.CreatedAt)
            .ThenBy(i => i.Id)
            .ToList();

        if (unnumbered.Count == 0)
        {
            logger.LogInformation("Invoice number retrofit: no issued invoices without a number");
            return;
        }

        var counter = db.Set<DocumentSequence>().Single(s => s.Series == DocumentSeries.Invoice);
        var prefix = numberingOptions.PrefixFor(DocumentSeries.Invoice);

        foreach (var invoice in unnumbered)
            invoice.AssignRetrofitNumber(DocumentNumber.Create(prefix, ++counter.LastValue));

        counter.Version = Guid.NewGuid();
        db.SaveChanges();

        // SPEC-003 SEC-6: summary of the numbers issued by the retrofit.
        logger.LogInformation(
            "Invoice number retrofit: numbered {Count} issued invoices from {FirstNumber} to {LastNumber}",
            unnumbered.Count, unnumbered[0].InvoiceNumber, unnumbered[^1].InvoiceNumber);
    }
}
