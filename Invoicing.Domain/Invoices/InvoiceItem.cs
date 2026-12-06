using Invoicing.Domain.Abstractions;

namespace Invoicing.Domain.Invoices;

public class InvoiceItem
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public string Description { get; private set; } = string.Empty;
    public int Quantity { get; private set; }
    public decimal UnitPrice { get; private set; }

    /// <summary>1-based order in which the line was added to its invoice (SPEC-002 BR-4a).</summary>
    public int Position { get; private set; }
    public decimal TotalPrice => Quantity * UnitPrice;

    private InvoiceItem() { } // For EF Core

    internal InvoiceItem(int position, string description, int quantity, decimal unitPrice)
    {
        if (string.IsNullOrWhiteSpace(description))
            throw new DomainException(InvoiceErrors.ItemDescriptionRequired,
                "Invoice item description is required.");

        if (quantity <= 0)
            throw new DomainException(InvoiceErrors.ItemQuantityNotPositive,
                "Invoice item quantity must be greater than zero.");

        if (unitPrice < 0)
            throw new DomainException(InvoiceErrors.ItemUnitPriceNegative,
                "Invoice item unit price cannot be negative.");

        Position = position;
        Description = description;
        Quantity = quantity;
        UnitPrice = unitPrice;
    }
}
