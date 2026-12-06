using Invoicing.Application.Common.Numbering;
using Invoicing.Domain.Numbering;

namespace Invoicing.Application.Tests.Common;

public class NumberingOptionsTests
{
    [Fact]
    public void Defaults_are_valid()
    {
        var options = new NumberingOptions();

        Assert.Empty(options.Validate());
        Assert.Equal("INV", options.PrefixFor(DocumentSeries.Invoice));
        Assert.Equal("CN", options.PrefixFor(DocumentSeries.CreditNote));
        Assert.Same(options, options.EnsureValid());
    }

    [Theory]
    [InlineData("", "CN")]
    [InlineData("ABCDEFGHIJK", "CN")]
    [InlineData("inv", "CN")]
    [InlineData("IN-V", "CN")]
    [InlineData("INV", "")]
    [InlineData("INV", "C N")]
    [InlineData("INV", "INV")]
    public void Invalid_or_duplicate_prefixes_fail_validation(string invoicePrefix, string creditNotePrefix)
    {
        var options = new NumberingOptions { InvoicePrefix = invoicePrefix, CreditNotePrefix = creditNotePrefix };

        Assert.NotEmpty(options.Validate());
        var ex = Assert.Throws<InvalidOperationException>(options.EnsureValid);
        Assert.Contains(NumberingOptions.SectionName, ex.Message);
    }
}
