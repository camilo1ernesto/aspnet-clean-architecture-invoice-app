using Invoicing.Domain.Abstractions;
using Invoicing.Domain.Customers;
using Invoicing.Domain.Invoices;

namespace Invoicing.Domain.Tests.Invoices;

public class InvoiceCreationTests
{
    private static readonly Customer Customer = new("John Doe", "johndoe@example.com");

    [Fact]
    public void Creates_items_from_lines()
    {
        var invoice = Invoice.CreateNew(Customer,
        [
            new InvoiceLine("Service", 2, 30m),
            new InvoiceLine("Support", 1, 40m)
        ]);

        Assert.Collection(invoice.Items,
            i => Assert.Equal(("Service", 2, 30m, 60m), (i.Description, i.Quantity, i.UnitPrice, i.TotalPrice)),
            i => Assert.Equal(("Support", 1, 40m, 40m), (i.Description, i.Quantity, i.UnitPrice, i.TotalPrice)));
        Assert.Equal(100m, invoice.TotalAmount);
        Assert.Equal(InvoiceStatus.Unpaid, invoice.Status);
    }

    [Fact]
    public void Lines_are_numbered_in_the_order_they_are_given()
    {
        var invoice = Invoice.CreateNew(Customer,
        [
            new InvoiceLine("Third-alphabetically", 1, 1m),
            new InvoiceLine("Alpha", 1, 2m),
            new InvoiceLine("Beta", 1, 3m)
        ]);

        Assert.Equal([1, 2, 3], invoice.Items.Select(i => i.Position));
        Assert.Equal(["Third-alphabetically", "Alpha", "Beta"], invoice.Items.Select(i => i.Description));
    }

    [Fact]
    public void Single_line_gets_position_one()
    {
        var invoice = Invoice.CreateNew(Customer, [new InvoiceLine("Service", 1, 10m)]);

        Assert.Equal(1, Assert.Single(invoice.Items).Position);
    }

    [Fact]
    public void Invoice_without_lines_has_no_positions()
    {
        Assert.Empty(Invoice.CreateNew(Customer, []).Items);
    }

    [Fact]
    public void Free_item_with_zero_unit_price_is_allowed()
    {
        var invoice = Invoice.CreateNew(Customer, [new InvoiceLine("Onboarding", 1, 0m)]);

        Assert.Equal(0m, invoice.TotalAmount);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Item_description_is_required(string? description)
    {
        var ex = Assert.Throws<DomainException>(() =>
            Invoice.CreateNew(Customer, [new InvoiceLine(description!, 1, 10m)]));

        Assert.Equal(InvoiceErrors.ItemDescriptionRequired, ex.Code);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Item_quantity_must_be_greater_than_zero(int quantity)
    {
        var ex = Assert.Throws<DomainException>(() =>
            Invoice.CreateNew(Customer, [new InvoiceLine("Service", quantity, 10m)]));

        Assert.Equal(InvoiceErrors.ItemQuantityNotPositive, ex.Code);
    }

    [Fact]
    public void Item_unit_price_cannot_be_negative()
    {
        var ex = Assert.Throws<DomainException>(() =>
            Invoice.CreateNew(Customer, [new InvoiceLine("Service", 1, -0.01m)]));

        Assert.Equal(InvoiceErrors.ItemUnitPriceNegative, ex.Code);
    }

    [Fact]
    public void Changing_the_source_lines_after_creation_does_not_affect_the_invoice()
    {
        var lines = new List<InvoiceLine> { new("Service", 1, 100m) };
        var invoice = Invoice.CreateNew(Customer, lines);

        lines.Add(new InvoiceLine("Extra", 1, 50m));
        lines.Clear();

        Assert.Single(invoice.Items);
        Assert.Equal(100m, invoice.TotalAmount);
    }

    [Fact]
    public void Items_cannot_be_modified_through_the_exposed_collection()
    {
        var invoice = Invoice.CreateNew(Customer, [new InvoiceLine("Service", 1, 100m)]);

        var asList = Assert.IsAssignableFrom<ICollection<InvoiceItem>>(invoice.Items);
        Assert.True(asList.IsReadOnly);
        Assert.Throws<NotSupportedException>(() => asList.Clear());
    }
}
