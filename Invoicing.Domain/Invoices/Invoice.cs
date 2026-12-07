using Invoicing.Domain.Abstractions;
using Invoicing.Domain.Customers;
using Invoicing.Domain.Numbering;

namespace Invoicing.Domain.Invoices;

public class Invoice : BaseEntity
{
    private readonly List<Payment> _payments = [];
    private readonly List<InvoiceItem> _items = [];

    public Customer Customer { get; private set; } = default!;
    public DateTime DueAt { get; private set; }
    public DateTime CreatedAt { get; private set; } = DateTime.UtcNow;
    public DateTime? SentAt { get; private set; }
    public DocumentNumber? InvoiceNumber { get; private set; }
    public InvoiceStatus Status { get; private set; } = InvoiceStatus.Unpaid;
    public IReadOnlyCollection<InvoiceItem> Items => _items.AsReadOnly();
    public IReadOnlyCollection<Payment> Payments => _payments.AsReadOnly();

    public decimal TotalAmount => Items.Sum(i => i.TotalPrice);
    public decimal AmountPaid => _payments.Sum(p => p.Amount);
    public decimal OutstandingBalance => TotalAmount - AmountPaid;

    public static Invoice CreateNew(Customer customer, IEnumerable<InvoiceLine> lines)
    {
        var invoice = new Invoice { Customer = customer };
        foreach (var line in lines)
            invoice._items.Add(new InvoiceItem(invoice._items.Count + 1, line.Description, line.Quantity, line.UnitPrice));
        return invoice;
    }

    public Payment RegisterPayment(decimal amount, string reference, DateTime receivedAt)
    {
        if (Status == InvoiceStatus.Unpaid)
            throw new DomainException(InvoiceErrors.PaymentInvoiceNotSent,
                "Payments can only be registered on a sent invoice.");

        if (amount <= 0)
            throw new DomainException(InvoiceErrors.PaymentAmountNotPositive,
                "Payment amount must be greater than zero.");

        if (string.IsNullOrWhiteSpace(reference))
            throw new DomainException(InvoiceErrors.PaymentReferenceRequired,
                "Payment reference is required.");

        if (_payments.Any(p => p.Reference == reference))
            throw new DomainException(InvoiceErrors.PaymentReferenceDuplicate,
                $"Payment reference '{reference}' has already been used.");

        if (amount > OutstandingBalance)
            throw new DomainException(InvoiceErrors.PaymentExceedsOutstandingBalance,
                $"Payment amount {amount} exceeds the outstanding balance {OutstandingBalance}.");

        var payment = new Payment(amount, reference, receivedAt);
        _payments.Add(payment);

        if (OutstandingBalance == 0)
            Status = InvoiceStatus.Paid;

        return payment;
    }

    /// <summary>Sends the invoice and assigns its number (SPEC-003 BR-1, BR-6).</summary>
    public void MarkAsSent(DocumentNumber invoiceNumber, DateTime sentAt)
    {
        ArgumentNullException.ThrowIfNull(invoiceNumber);

        if (Status != InvoiceStatus.Unpaid)
            throw new DomainException(InvoiceErrors.InvoiceAlreadySent,
                "Invoice has already been sent.");

        InvoiceNumber = invoiceNumber;
        Status = InvoiceStatus.Sent;
        SentAt = sentAt;
        DueAt = sentAt.AddMonths(1);
    }

    /// <summary>
    /// Numbers an invoice that was issued before numbering existed (SPEC-003 BR-11).
    /// Only issued invoices without a number qualify; status and dates are not changed.
    /// </summary>
    public void AssignRetrofitNumber(DocumentNumber invoiceNumber)
    {
        ArgumentNullException.ThrowIfNull(invoiceNumber);

        if (InvoiceNumber is not null)
            throw new DomainException(InvoiceErrors.NumberAlreadyAssigned,
                "Invoice already has a number.");

        if (Status == InvoiceStatus.Unpaid)
            throw new DomainException(InvoiceErrors.NumberNotIssued,
                "An unsent invoice is numbered when it is sent.");

        InvoiceNumber = invoiceNumber;
    }
}