using Invoicing.Domain.Abstractions;
using Invoicing.Domain.Numbering;

namespace Invoicing.Domain.Tests.Numbering;

public class DocumentNumberTests
{
    [Theory]
    [InlineData("INV", 1, "INV-000001")]
    [InlineData("INV", 42, "INV-000042")]
    [InlineData("INV", 999999, "INV-999999")]
    [InlineData("INV", 1000000, "INV-1000000")]
    [InlineData("CN", 7, "CN-000007")]
    [InlineData("A", 1, "A-000001")]
    [InlineData("FAC2026XYZ", 3, "FAC2026XYZ-000003")]
    public void Formats_prefix_and_zero_padded_sequence(string prefix, long sequence, string expected)
    {
        var number = DocumentNumber.Create(prefix, sequence);

        Assert.Equal(expected, number.ToString());
        Assert.Equal(prefix, number.Prefix);
        Assert.Equal(sequence, number.Sequence);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("inv")]
    [InlineData("IN-V")]
    [InlineData("IN V")]
    [InlineData("ÄBC")]
    [InlineData("ABCDEFGHIJK")]
    public void Rejects_invalid_prefix(string? prefix)
    {
        var ex = Assert.Throws<DomainException>(() => DocumentNumber.Create(prefix!, 1));

        Assert.Equal(DocumentNumberErrors.PrefixInvalid, ex.Code);
        Assert.False(DocumentNumber.IsValidPrefix(prefix));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Rejects_non_positive_sequence(long sequence)
    {
        var ex = Assert.Throws<DomainException>(() => DocumentNumber.Create("INV", sequence));

        Assert.Equal(DocumentNumberErrors.SequenceNotPositive, ex.Code);
    }

    [Theory]
    [InlineData("INV-000042")]
    [InlineData("INV-1000000")]
    [InlineData("CN-000001")]
    public void Parse_round_trips_formatted_value(string value)
    {
        Assert.Equal(value, DocumentNumber.Parse(value).ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("INV")]
    [InlineData("INV-")]
    [InlineData("-000001")]
    [InlineData("INV-00042")]
    [InlineData("INV-0000042")]
    [InlineData("INV-00004A")]
    [InlineData("INV-000000")]
    [InlineData("inv-000001")]
    public void Parse_rejects_malformed_value(string value)
    {
        var ex = Assert.Throws<DomainException>(() => DocumentNumber.Parse(value));

        Assert.Contains(ex.Code, new[]
        {
            DocumentNumberErrors.FormatInvalid, DocumentNumberErrors.PrefixInvalid, DocumentNumberErrors.SequenceNotPositive
        });
    }

    [Fact]
    public void Numbers_with_same_prefix_and_sequence_are_equal()
    {
        Assert.Equal(DocumentNumber.Create("INV", 5), DocumentNumber.Parse("INV-000005"));
        Assert.NotEqual(DocumentNumber.Create("INV", 5), DocumentNumber.Create("CN", 5));
    }
}
