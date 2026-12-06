using Invoicing.Domain.Invoices;

namespace Invoicing.Application.Tests.Fakes;

internal class FakeInvoiceRepository : IInvoiceRepository
{
    public List<Invoice> Invoices { get; } = [];
    public HashSet<string> ExistingPaymentReferences { get; } = [];
    public List<CancellationToken> ReceivedTokens { get; } = [];

    /// <summary>When set, each load returns what it produces, like a fresh read from storage.</summary>
    public Func<Guid, Invoice?>? Loader { get; set; }

    public void Add(Invoice invoice) => Invoices.Add(invoice);

    public Task<IEnumerable<Invoice>> GetAllAsync() => Task.FromResult<IEnumerable<Invoice>>(Invoices);

    public Task<Invoice?> GetByIdAsync(Guid invoiceId, CancellationToken cancellationToken)
    {
        ReceivedTokens.Add(cancellationToken);
        return Task.FromResult(Loader is not null
            ? Loader(invoiceId)
            : Invoices.SingleOrDefault(i => i.Id == invoiceId));
    }

    public Task<bool> PaymentReferenceExistsAsync(string reference, CancellationToken cancellationToken)
    {
        ReceivedTokens.Add(cancellationToken);
        return Task.FromResult(ExistingPaymentReferences.Contains(reference));
    }
}
