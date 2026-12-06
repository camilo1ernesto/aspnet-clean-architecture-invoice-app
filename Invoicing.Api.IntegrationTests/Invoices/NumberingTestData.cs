using Invoicing.Domain.Numbering;
using Invoicing.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Invoicing.Api.IntegrationTests.Invoices;

internal static class NumberingTestData
{
    // The counter is an internal Infrastructure model; tests read it through the model metadata only.
    public static async Task<long> LastCounterValueAsync(IServiceProvider services, DocumentSeries series)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await LastCounterValueAsync(db, series);
    }

    public static async Task<long> LastCounterValueAsync(ApplicationDbContext db, DocumentSeries series)
    {
        var entityType = db.Model.GetEntityTypes().Single(e => e.ClrType.Name == "DocumentSequence");
        var rows = (IQueryable<object>)typeof(DbContext).GetMethod(nameof(DbContext.Set), Type.EmptyTypes)!
            .MakeGenericMethod(entityType.ClrType).Invoke(db, null)!;
        var row = (await rows.AsNoTracking().ToListAsync())
            .Single(r => (DocumentSeries)entityType.FindProperty("Series")!.PropertyInfo!.GetValue(r)! == series);
        return (long)entityType.FindProperty("LastValue")!.PropertyInfo!.GetValue(row)!;
    }
}
