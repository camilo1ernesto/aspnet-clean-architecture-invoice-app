using Invoicing.Application.Common.Behaviors;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Invoicing.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddMediatR(c =>
        {
            c.RegisterServicesFromAssembly(typeof(DependencyInjection).Assembly);
            c.AddOpenBehavior(typeof(DomainExceptionTranslationBehavior<,>));
        });
        // ADR-005 decision 9 (amendment C6): sending reads time from the BCL TimeProvider; tests replace it.
        services.TryAddSingleton(TimeProvider.System);
        return services;
    }
}