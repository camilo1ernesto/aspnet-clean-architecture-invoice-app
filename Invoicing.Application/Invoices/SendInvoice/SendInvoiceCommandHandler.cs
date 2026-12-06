using Invoicing.Application.Common.Exceptions;
using Invoicing.Application.Common.Numbering;
using Invoicing.Domain.Invoices;
using Invoicing.Domain.Numbering;
using MediatR;

namespace Invoicing.Application.Invoices.SendInvoice;

/// <summary>
/// Sends an invoice and assigns its number (SPEC-003, ADR-005 decisions 4 and 5). The number and the
/// invoice commit together, so a failed send consumes no number. A lost concurrency check retries the
/// whole operation with fresh state.
/// </summary>
internal class SendInvoiceCommandHandler(
    IInvoiceRepository invoiceRepository,
    IDocumentNumberSequence numberSequence,
    IUnitOfWork unitOfWork,
    NumberingOptions numberingOptions,
    TimeProvider timeProvider)
    : IRequestHandler<SendInvoiceCommand, SendInvoiceResponse>
{
    internal const int MaxAttempts = 3;

    public async Task<SendInvoiceResponse> Handle(SendInvoiceCommand request, CancellationToken cancellationToken)
    {
        ConcurrencyConflictException? lastConflict = null;

        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            try
            {
                return await SendAsync(request.InvoiceId, cancellationToken);
            }
            catch (ConcurrencyConflictException ex)
            {
                lastConflict = ex;
                unitOfWork.Reset();
            }
            catch
            {
                // Release the reservation now rather than when the request scope ends.
                unitOfWork.Reset();
                throw;
            }
        }

        throw new ConflictException(InvoiceErrors.NumberConcurrencyConflict,
            $"Invoice '{request.InvoiceId}' could not be numbered after {MaxAttempts} attempts. Retry the request.",
            lastConflict);
    }

    private async Task<SendInvoiceResponse> SendAsync(Guid invoiceId, CancellationToken cancellationToken)
    {
        // Reserve before loading: the invoice is then read inside the reservation, so a concurrent send
        // of the same invoice sees it as already sent instead of racing it.
        var sequence = await numberSequence.NextAsync(DocumentSeries.Invoice, cancellationToken);

        var invoice = await invoiceRepository.GetByIdAsync(invoiceId, cancellationToken)
            ?? throw new NotFoundException($"Invoice '{invoiceId}' was not found.");

        var number = DocumentNumber.Create(numberingOptions.PrefixFor(DocumentSeries.Invoice), sequence);
        invoice.MarkAsSent(number, timeProvider.GetUtcNow().UtcDateTime);

        await unitOfWork.CommitAsync(cancellationToken);

        return new SendInvoiceResponse(invoice.Id, number.ToString(), invoice.SentAt!.Value, invoice.DueAt);
    }
}
