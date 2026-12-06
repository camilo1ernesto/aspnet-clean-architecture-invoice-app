using Invoicing.Application;
using Invoicing.Application.Common.Exceptions;
using Invoicing.Domain.Customers;
using Invoicing.Domain.Invoices;
using Microsoft.EntityFrameworkCore;

namespace Invoicing.Infrastructure;

public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
    : DbContext(options), IUnitOfWork
{
    internal const string VersionProperty = "Version";

    // ADR-005 decision 6: process-wide lock for reserve-and-commit on InMemory. The InMemory provider
    // enforces concurrency tokens but does not save atomically when a check fails, so conflicts must be
    // prevented, not just detected. Remove with the move to a relational provider.
    private static readonly SemaphoreSlim NumberingLock = new(1, 1);
    internal static readonly TimeSpan NumberingLockTimeout = TimeSpan.FromSeconds(5);
    private bool _holdsNumberingLock;

    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<Customer> Customers => Set<Customer>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
        => modelBuilder.ApplyConfigurationsFromAssembly(typeof(ApplicationDbContext).Assembly);

    public async Task CommitAsync(CancellationToken cancellationToken)
    {
        try
        {
            RenewInvoiceVersions();
            await base.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            // ADR-005 amendment C1: Application cannot reference EF types (PER-4).
            throw new ConcurrencyConflictException(ex);
        }
        finally
        {
            ReleaseNumberingLock();
        }
    }

    public void Reset()
    {
        ChangeTracker.Clear();
        ReleaseNumberingLock();
    }

    internal async Task AcquireNumberingLockAsync(CancellationToken cancellationToken)
    {
        if (_holdsNumberingLock) return;
        // Bounded wait: a stalled holder makes others fail with a retryable conflict instead of queueing forever.
        if (!await NumberingLock.WaitAsync(NumberingLockTimeout, cancellationToken))
            throw new ConcurrencyConflictException();
        _holdsNumberingLock = true;
    }

    public override void Dispose()
    {
        ReleaseNumberingLock();
        base.Dispose();
    }

    public override ValueTask DisposeAsync()
    {
        ReleaseNumberingLock();
        return base.DisposeAsync();
    }

    private void ReleaseNumberingLock()
    {
        if (!_holdsNumberingLock) return;
        _holdsNumberingLock = false;
        NumberingLock.Release();
    }

    // A changed invoice gets a new token, so a concurrent change based on stale data fails (ADR-005 decision 5).
    private void RenewInvoiceVersions()
    {
        ChangeTracker.DetectChanges();
        foreach (var entry in ChangeTracker.Entries<Invoice>())
            if (entry.State is EntityState.Added or EntityState.Modified)
                entry.Property(VersionProperty).CurrentValue = Guid.NewGuid();
    }
}
