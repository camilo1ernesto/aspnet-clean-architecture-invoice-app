using Invoicing.Domain.Abstractions;
using Invoicing.Domain.Customers;
using Invoicing.Domain.Invoices;
using Invoicing.Domain.Numbering;

namespace Invoicing.Domain.Tests.Invoices;

public class InvoiceSendingTests
{
    private static readonly DateTime SentAt = new(2026, 1, 31, 9, 30, 0, DateTimeKind.Utc);
    private static readonly DocumentNumber Number = DocumentNumber.Create("INV", 42);

    private static Invoice CreateInvoice() =>
        Invoice.CreateNew(new Customer("John Doe", "johndoe@example.com"), [new InvoiceLine("Service", 1, 100m)]);

    private static Invoice CreateIssuedInvoiceWithoutNumber(InvoiceStatus status)
    {
        // Simulates an invoice issued before numbering existed, as loaded from storage.
        var invoice = CreateInvoice();
        typeof(Invoice).GetProperty(nameof(Invoice.Status))!.SetValue(invoice, status);
        return invoice;
    }

    [Fact]
    public void New_invoice_has_no_number_and_no_send_time()
    {
        var invoice = CreateInvoice();

        Assert.Null(invoice.InvoiceNumber);
        Assert.Null(invoice.SentAt);
    }

    [Fact]
    public void Sending_assigns_number_status_and_dates_from_the_given_time()
    {
        var invoice = CreateInvoice();

        invoice.MarkAsSent(Number, SentAt);

        Assert.Equal(Number, invoice.InvoiceNumber);
        Assert.Equal(InvoiceStatus.Sent, invoice.Status);
        Assert.Equal(SentAt, invoice.SentAt);
        Assert.Equal(new DateTime(2026, 2, 28, 9, 30, 0, DateTimeKind.Utc), invoice.DueAt);
    }

    [Fact]
    public void Sent_invoice_cannot_be_sent_again_and_keeps_its_number()
    {
        var invoice = CreateInvoice();
        invoice.MarkAsSent(Number, SentAt);

        var ex = Assert.Throws<DomainException>(() =>
            invoice.MarkAsSent(DocumentNumber.Create("INV", 43), SentAt.AddDays(1)));

        Assert.Equal(InvoiceErrors.InvoiceAlreadySent, ex.Code);
        Assert.Equal(Number, invoice.InvoiceNumber);
        Assert.Equal(SentAt, invoice.SentAt);
    }

    [Fact]
    public void Paid_invoice_cannot_be_sent_again_and_keeps_its_number()
    {
        var invoice = CreateInvoice();
        invoice.MarkAsSent(Number, SentAt);
        invoice.RegisterPayment(100m, "REF-1", SentAt.AddDays(2));

        var ex = Assert.Throws<DomainException>(() => invoice.MarkAsSent(DocumentNumber.Create("INV", 43), SentAt));

        Assert.Equal(InvoiceErrors.InvoiceAlreadySent, ex.Code);
        Assert.Equal(InvoiceStatus.Paid, invoice.Status);
        Assert.Equal(Number, invoice.InvoiceNumber);
    }

    [Fact]
    public void Sending_requires_a_number()
    {
        Assert.Throws<ArgumentNullException>(() => CreateInvoice().MarkAsSent(null!, SentAt));
    }

    [Theory]
    [InlineData(InvoiceStatus.Sent)]
    [InlineData(InvoiceStatus.Overdue)]
    [InlineData(InvoiceStatus.Paid)]
    public void Issued_invoice_without_number_can_be_retrofitted(InvoiceStatus status)
    {
        var invoice = CreateIssuedInvoiceWithoutNumber(status);

        invoice.AssignRetrofitNumber(Number);

        Assert.Equal(Number, invoice.InvoiceNumber);
        Assert.Equal(status, invoice.Status);
    }

    [Fact]
    public void Unsent_invoice_cannot_be_retrofitted()
    {
        var invoice = CreateInvoice();

        var ex = Assert.Throws<DomainException>(() => invoice.AssignRetrofitNumber(Number));

        Assert.Equal(InvoiceErrors.NumberNotIssued, ex.Code);
        Assert.Null(invoice.InvoiceNumber);
    }

    [Fact]
    public void Numbered_invoice_cannot_be_retrofitted()
    {
        var invoice = CreateInvoice();
        invoice.MarkAsSent(Number, SentAt);

        var ex = Assert.Throws<DomainException>(() => invoice.AssignRetrofitNumber(DocumentNumber.Create("INV", 1)));

        Assert.Equal(InvoiceErrors.NumberAlreadyAssigned, ex.Code);
        Assert.Equal(Number, invoice.InvoiceNumber);
    }
}
