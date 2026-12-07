namespace Invoicing.Application.Invoices.ExportInvoices;

public static class ExportErrors
{
    public const string InvalidDateRange = "export.invalid_date_range";
    public const string RangeTooLarge = "export.range_too_large";
    public const string InvalidFilter = "export.invalid_filter";
    public const string UnsupportedFormat = "export.unsupported_format";
    public const string TooManyRows = "export.too_many_rows";
}
