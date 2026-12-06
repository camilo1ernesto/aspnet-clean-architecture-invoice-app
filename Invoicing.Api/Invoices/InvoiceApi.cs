using Invoicing.Application;
using Invoicing.Application.Invoices.GetInvoices;
using Invoicing.Application.Invoices.RegisterPayment;
using Invoicing.Application.Invoices.SendInvoice;
using MediatR;

namespace Invoicing.Api.Invoices;

public static class InvoiceApi
{
    public static void RegisterInvoiceApi(this WebApplication app)
    {
        app.MapPost("/invoices", async (
            CreateInvoiceRequest request, IMediator mediator, CancellationToken cancellationToken) =>
        {
            var command = new CreateInvoiceCommand(
                request.CustomerId, request.Items.Select(i => new CreateInvoiceLine(
                    i.Description,
                    i.Quantity,
                    i.UnitPrice
                )).ToList());

            var newInvoiceId = await mediator.Send(command, cancellationToken);
            return TypedResults.Created($"/invoices/{newInvoiceId}", newInvoiceId);
        }).WithName("CreateInvoice");

        app.MapGet("/invoices", async (IMediator mediator) =>
        {
            var invoices = await mediator.Send(new GetInvoicesQuery());
            return TypedResults.Ok(invoices);
        }).WithName("GetInvoices");

        app.MapPost("/invoices/{invoiceId:guid}/send", async (
            Guid invoiceId, IMediator mediator, ILoggerFactory loggerFactory, CancellationToken cancellationToken) =>
        {
            var sent = await mediator.Send(new SendInvoiceCommand(invoiceId), cancellationToken);
            // SPEC-003 SEC-6 interim audit: sending issues a legal number. No personal data is logged.
            loggerFactory.CreateLogger("Invoicing.Invoices.Send").LogInformation(
                "Invoice {InvoiceId} sent with number {InvoiceNumber} at {SentAt:O}",
                sent.Id, sent.InvoiceNumber, sent.SentAt);
            return TypedResults.Ok(sent);
        }).WithName("SendInvoice");

        app.MapPost("/invoices/{invoiceId:guid}/payments", async (
            Guid invoiceId, RegisterPaymentRequest request, IMediator mediator, CancellationToken cancellationToken) =>
        {
            var command = new RegisterPaymentCommand(invoiceId, request.Amount, request.Reference);
            var payment = await mediator.Send(command, cancellationToken);
            return TypedResults.Created(default(string), payment);
        }).WithName("RegisterPayment");
    }
}