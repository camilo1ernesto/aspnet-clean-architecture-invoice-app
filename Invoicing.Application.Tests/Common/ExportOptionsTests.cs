using Invoicing.Application.Invoices.ExportInvoices;

namespace Invoicing.Application.Tests.Common;

public class ExportOptionsTests
{
    [Fact]
    public void Valid_currency_passes() =>
        Assert.Empty(new ExportOptions { Currency = "EUR" }.Validate());

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("EU")]
    [InlineData("EURO")]
    [InlineData("eur")]
    [InlineData("E1R")]
    public void Missing_or_invalid_currency_fails(string? currency)
    {
        var options = new ExportOptions { Currency = currency };

        Assert.NotEmpty(options.Validate());
        Assert.Throws<InvalidOperationException>(options.EnsureValid);
    }

    [Fact]
    public void Non_positive_rate_limit_fails() =>
        Assert.NotEmpty(new ExportOptions { Currency = "EUR", RateLimitPerMinute = 0 }.Validate());
}
