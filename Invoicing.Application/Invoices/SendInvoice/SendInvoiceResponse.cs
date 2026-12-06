namespace Invoicing.Application.Invoices.SendInvoice;

public record SendInvoiceResponse(Guid Id, string InvoiceNumber, DateTime SentAt, DateTime DueAt);
