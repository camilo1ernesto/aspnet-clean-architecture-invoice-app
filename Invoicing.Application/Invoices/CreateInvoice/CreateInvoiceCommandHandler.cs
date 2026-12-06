using Invoicing.Application.Common.Exceptions;
using Invoicing.Domain;
using Invoicing.Domain.Invoices;
using MediatR;

namespace Invoicing.Application;

internal class CreateInvoiceCommandHandler(
    IInvoiceRepository invoiceRepository,
    ICustomerRepository customerRepository,
    IUnitOfWork unitOfWork
) : IRequestHandler<CreateInvoiceCommand, Guid>
{
    public async Task<Guid> Handle(
        CreateInvoiceCommand request, CancellationToken cancellationToken)
    {
        var customer = await customerRepository.GetByIdAsync(request.CustomerId)
            ?? throw new NotFoundException($"Customer '{request.CustomerId}' was not found.");

        var lines = request.Items.Select(i => new InvoiceLine(i.Description, i.Quantity, i.UnitPrice));

        var invoice = Invoice.CreateNew(customer, lines);
        invoiceRepository.Add(invoice);
        
        await unitOfWork.CommitAsync(cancellationToken);
        return invoice.Id;
    }
}