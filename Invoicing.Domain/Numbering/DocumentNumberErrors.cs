namespace Invoicing.Domain.Numbering;

public static class DocumentNumberErrors
{
    public const string PrefixInvalid = "document_number.prefix_invalid";
    public const string SequenceNotPositive = "document_number.sequence_not_positive";
    public const string FormatInvalid = "document_number.format_invalid";
}
