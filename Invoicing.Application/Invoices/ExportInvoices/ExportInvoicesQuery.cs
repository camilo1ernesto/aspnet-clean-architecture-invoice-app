using MediatR;

namespace Invoicing.Application.Invoices.ExportInvoices;

/// <summary>
/// Raw export parameters (SPEC-002 BR-2). Text values are parsed by the handler so that unknown values
/// get a 422 with a code instead of a framework 400. Dates are ISO-8601, interpreted as UTC.
/// </summary>
public record ExportInvoicesQuery(
    string? Level,
    string? Format,
    IReadOnlyList<string>? Statuses,
    Guid? CustomerId,
    string? CreatedFrom,
    string? CreatedTo) : IRequest<InvoiceExportResult>;
