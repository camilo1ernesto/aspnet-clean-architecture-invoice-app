using MediatR;

namespace Invoicing.Application.Invoices.SendInvoice;

public record SendInvoiceCommand(Guid InvoiceId) : IRequest<SendInvoiceResponse>;
