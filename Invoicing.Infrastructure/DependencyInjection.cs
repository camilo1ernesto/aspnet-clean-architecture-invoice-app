using Invoicing.Application;
using Invoicing.Infrastructure.Data.Numbering;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Invoicing.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        services.AddDbContext<ApplicationDbContext>(o =>
            o.UseInMemoryDatabase("InvoiceDb"));
        // Forward to the scoped context AddDbContext registers, so repositories and the unit of work share it (INF-5, PER-3).
        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<ApplicationDbContext>());
        services.AddScoped<ICustomerRepository, CustomerRepository>();
        services.AddScoped<IInvoiceRepository, InvoiceRepository>();
        services.AddScoped<IDocumentNumberSequence, DocumentNumberSequence>();
        return services;
    }
}