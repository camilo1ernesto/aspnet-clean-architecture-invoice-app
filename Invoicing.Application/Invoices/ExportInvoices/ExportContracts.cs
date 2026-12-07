using Invoicing.Domain.Invoices;

namespace Invoicing.Application.Invoices.ExportInvoices;

public enum ExportLevel
{
    Invoice,
    Line
}

/// <summary>Validated export filters, combined with AND (SPEC-002 BR-2). The range is [from, to) in UTC.</summary>
public sealed record ExportCriteria(
    DateTime CreatedFrom,
    DateTime CreatedTo,
    IReadOnlyCollection<InvoiceStatus> Statuses,
    Guid? CustomerId);

/// <summary>One row per invoice, columns in SPEC-002 BR-4 order. Money values come from the Domain (BR-5).</summary>
public sealed record InvoiceExportRow(
    string? InvoiceNumber,
    Guid InvoiceId,
    string CustomerName,
    DateTime CreatedAtUtc,
    DateTime? SentAtUtc,
    DateTime? DueAtUtc,
    string Status,
    string Currency,
    int LineCount,
    decimal TotalAmount,
    decimal AmountPaid,
    decimal OutstandingBalance);

/// <summary>One row per invoice line, columns in SPEC-002 BR-4a order. No invoice-level amounts.</summary>
public sealed record InvoiceLineExportRow(
    string? InvoiceNumber,
    Guid InvoiceId,
    string CustomerName,
    DateTime CreatedAtUtc,
    string Status,
    string Currency,
    int LineNumber,
    string Description,
    int Quantity,
    decimal UnitPrice,
    decimal LineTotal);

/// <summary>
/// A validated export, ready to stream. Rows are read only when <see cref="WriteToAsync"/> runs, so every
/// check has already passed before the response starts (SPEC-002 §3.5, ADR-004 decision 4).
/// <see cref="RowCount"/> is the pre-flight count; <see cref="WriteToAsync"/> returns the rows actually written.
/// </summary>
public sealed record InvoiceExportResult(
    string FileName,
    string ContentType,
    ExportLevel Level,
    int RowCount,
    Func<Stream, CancellationToken, Task<int>> WriteToAsync);
