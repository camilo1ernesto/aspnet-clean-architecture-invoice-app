using Invoicing.Domain.Abstractions;

namespace Invoicing.Domain.Numbering;

/// <summary>
/// A readable document number such as <c>INV-000042</c> (SPEC-003 BR-2, BR-7, BR-8; ADR-005 decision 2).
/// This is the only place the number format rule lives.
/// </summary>
public sealed record DocumentNumber
{
    public const int MaxPrefixLength = 10;
    private const int MinDigits = 6;

    public string Prefix { get; }
    public long Sequence { get; }

    private DocumentNumber(string prefix, long sequence)
    {
        Prefix = prefix;
        Sequence = sequence;
    }

    public static DocumentNumber Create(string prefix, long sequence)
    {
        if (!IsValidPrefix(prefix))
            throw new DomainException(DocumentNumberErrors.PrefixInvalid,
                $"Prefix must be 1-{MaxPrefixLength} characters from A-Z and 0-9.");

        if (sequence <= 0)
            throw new DomainException(DocumentNumberErrors.SequenceNotPositive,
                "Sequence must be greater than zero.");

        return new DocumentNumber(prefix, sequence);
    }

    /// <summary>Parses the formatted value, for example <c>INV-000042</c>.</summary>
    public static DocumentNumber Parse(string value)
    {
        var separator = value?.LastIndexOf('-') ?? -1;
        var digits = separator < 0 ? "" : value![(separator + 1)..];

        if (separator <= 0
            || digits.Length < MinDigits
            || !digits.All(char.IsAsciiDigit)
            || !long.TryParse(digits, out var sequence)
            || digits.Length != Format(sequence).Length)
            throw new DomainException(DocumentNumberErrors.FormatInvalid,
                $"'{value}' is not a valid document number.");

        return Create(value![..separator], sequence);
    }

    public static bool IsValidPrefix(string? prefix) =>
        !string.IsNullOrEmpty(prefix)
        && prefix.Length <= MaxPrefixLength
        && prefix.All(c => c is >= 'A' and <= 'Z' or >= '0' and <= '9');

    public override string ToString() => $"{Prefix}-{Format(Sequence)}";

    private static string Format(long sequence) => sequence.ToString($"D{MinDigits}");
}
