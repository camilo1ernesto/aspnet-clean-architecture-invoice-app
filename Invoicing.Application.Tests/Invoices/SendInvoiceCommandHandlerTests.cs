using Invoicing.Application.Common.Exceptions;
using Invoicing.Application.Common.Numbering;
using Invoicing.Application.Invoices.SendInvoice;
using Invoicing.Application.Tests.Fakes;
using Invoicing.Domain.Abstractions;
using Invoicing.Domain.Customers;
using Invoicing.Domain.Invoices;
using Invoicing.Domain.Numbering;

namespace Invoicing.Application.Tests.Invoices;

public class SendInvoiceCommandHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 3, 10, 8, 0, 0, TimeSpan.Zero);

    private readonly FakeInvoiceRepository _repository = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakeDocumentNumberSequence _sequence;
    private readonly NumberingOptions _options = new();
    private readonly FixedTimeProvider _time = new(Now);

    public SendInvoiceCommandHandlerTests() => _sequence = new FakeDocumentNumberSequence(_unitOfWork);

    private SendInvoiceCommandHandler CreateHandler() =>
        new(_repository, _sequence, _unitOfWork, _options, _time);

    private Invoice AddInvoice()
    {
        var invoice = Invoice.CreateNew(new Customer("John Doe", "johndoe@example.com"),
            [new InvoiceLine("Service", 1, 100m)]);
        _repository.Invoices.Add(invoice);
        return invoice;
    }

    private async Task<SendInvoiceResponse> SendAsync(Guid invoiceId, CancellationToken cancellationToken = default)
    {
        try
        {
            return await CreateHandler().Handle(new SendInvoiceCommand(invoiceId), cancellationToken);
        }
        finally
        {
            // A real request scope ends here, discarding anything uncommitted.
            _sequence.DiscardPending();
        }
    }

    [Fact]
    public async Task Sends_invoice_with_first_number_and_commits_once()
    {
        var invoice = AddInvoice();

        var response = await SendAsync(invoice.Id);

        Assert.Equal(new SendInvoiceResponse(invoice.Id, "INV-000001", Now.UtcDateTime, Now.UtcDateTime.AddMonths(1)), response);
        Assert.Equal(InvoiceStatus.Sent, invoice.Status);
        Assert.Equal("INV-000001", invoice.InvoiceNumber?.ToString());
        Assert.Equal(1, _unitOfWork.CommitCount);
        Assert.Equal(DocumentSeries.Invoice, Assert.Single(_sequence.RequestedSeries));
    }

    [Fact]
    public async Task Consecutive_sends_get_consecutive_numbers_in_send_order()
    {
        var first = AddInvoice();
        var second = AddInvoice();

        var a = await SendAsync(first.Id);
        _time.Now = Now.AddMinutes(1);
        var b = await SendAsync(second.Id);

        Assert.Equal("INV-000001", a.InvoiceNumber);
        Assert.Equal("INV-000002", b.InvoiceNumber);
        Assert.True(b.SentAt > a.SentAt);
    }

    [Fact]
    public async Task Uses_the_configured_invoice_prefix()
    {
        _options.InvoicePrefix = "FAC";

        var response = await SendAsync(AddInvoice().Id);

        Assert.Equal("FAC-000001", response.InvoiceNumber);
    }

    [Fact]
    public async Task Unknown_invoice_throws_not_found_and_consumes_no_number()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => SendAsync(Guid.NewGuid()));

        Assert.Equal(1, _unitOfWork.ResetCount); // reservation released immediately, not at scope end
        Assert.Equal(0, _unitOfWork.CommitCount);
        Assert.Equal(0, _sequence.LastCommitted(DocumentSeries.Invoice));
    }

    [Fact]
    public async Task Already_sent_invoice_is_rejected_and_consumes_no_number()
    {
        var invoice = AddInvoice();
        await SendAsync(invoice.Id);

        var ex = await Assert.ThrowsAsync<DomainException>(() => SendAsync(invoice.Id));

        Assert.Equal(InvoiceErrors.InvoiceAlreadySent, ex.Code);
        Assert.Equal(1, _unitOfWork.ResetCount);
        Assert.Equal("INV-000001", invoice.InvoiceNumber?.ToString());
        Assert.Equal(1, _unitOfWork.CommitCount);
        Assert.Equal(1, _sequence.LastCommitted(DocumentSeries.Invoice));
        Assert.Equal("INV-000002", (await SendAsync(AddInvoice().Id)).InvoiceNumber);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Concurrency_conflicts_are_retried_with_fresh_state(int conflicts)
    {
        var invoiceId = AddInvoice().Id;
        // Each load returns a fresh copy, as a reload after Reset would.
        _repository.Loader = _ => Invoice.CreateNew(new Customer("John Doe", "johndoe@example.com"),
            [new InvoiceLine("Service", 1, 100m)]);
        _unitOfWork.ConflictsToThrow = conflicts;

        var response = await SendAsync(invoiceId);

        Assert.Equal("INV-000001", response.InvoiceNumber);
        Assert.Equal(conflicts, _unitOfWork.ResetCount);
        Assert.Equal(1, _unitOfWork.CommitCount);
        Assert.Equal(conflicts + 1, _sequence.RequestedSeries.Count);
    }

    [Fact]
    public async Task Exhausted_retries_throw_number_conflict_and_consume_no_number()
    {
        var invoice = AddInvoice();
        _repository.Loader = _ => Invoice.CreateNew(new Customer("John Doe", "johndoe@example.com"),
            [new InvoiceLine("Service", 1, 100m)]);
        _unitOfWork.ConflictsToThrow = SendInvoiceCommandHandler.MaxAttempts;

        var ex = await Assert.ThrowsAsync<ConflictException>(() => SendAsync(invoice.Id));

        Assert.Equal(InvoiceErrors.NumberConcurrencyConflict, ex.Code);
        Assert.IsType<ConcurrencyConflictException>(ex.InnerException);
        Assert.Equal(SendInvoiceCommandHandler.MaxAttempts, _unitOfWork.ResetCount);
        Assert.Equal(0, _unitOfWork.CommitCount);
        Assert.Equal(0, _sequence.LastCommitted(DocumentSeries.Invoice));
    }

    [Fact]
    public async Task Cancellation_token_is_passed_to_every_port()
    {
        using var cts = new CancellationTokenSource();

        await SendAsync(AddInvoice().Id, cts.Token);

        Assert.All(_repository.ReceivedTokens, t => Assert.Equal(cts.Token, t));
        Assert.Equal(cts.Token, Assert.Single(_sequence.ReceivedTokens));
        Assert.Equal(cts.Token, Assert.Single(_unitOfWork.ReceivedTokens));
    }
}
