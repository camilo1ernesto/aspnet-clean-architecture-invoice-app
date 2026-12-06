using Invoicing.Application;
using Invoicing.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Invoicing.Api.IntegrationTests.Infrastructure;

// INF-5, PER-3: within a request scope, the unit of work must be the same DbContext the repositories use,
// otherwise CommitAsync saves an empty context and changes are silently lost (GitHub issue #2).
public class UnitOfWorkRegistrationTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    [Fact]
    public void Unit_of_work_is_the_same_context_as_the_repositories_within_a_scope()
    {
        using var scope = factory.Services.CreateScope();

        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        Assert.Same(dbContext, unitOfWork);
    }

    [Fact]
    public void Each_scope_gets_its_own_unit_of_work()
    {
        using var first = factory.Services.CreateScope();
        using var second = factory.Services.CreateScope();

        Assert.NotSame(
            first.ServiceProvider.GetRequiredService<IUnitOfWork>(),
            second.ServiceProvider.GetRequiredService<IUnitOfWork>());
    }

    [Fact]
    public async Task Changes_made_through_a_repository_are_saved_by_the_injected_unit_of_work()
    {
        var customerName = $"Customer {Guid.NewGuid():N}";

        using (var scope = factory.Services.CreateScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

            dbContext.Customers.Add(new Domain.Customers.Customer(customerName, "uow@example.com"));
            await unitOfWork.CommitAsync(CancellationToken.None);
        }

        using (var scope = factory.Services.CreateScope())
        {
            var repository = scope.ServiceProvider.GetRequiredService<ICustomerRepository>();
            var customers = await repository.GetAllAsync();

            Assert.Contains(customers, c => c.Name == customerName);
        }
    }
}
