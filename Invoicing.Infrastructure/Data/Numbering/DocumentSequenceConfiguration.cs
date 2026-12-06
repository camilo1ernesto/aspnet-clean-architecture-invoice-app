using Invoicing.Domain.Numbering;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Invoicing.Infrastructure.Data.Numbering;

internal class DocumentSequenceConfiguration : IEntityTypeConfiguration<DocumentSequence>
{
    public void Configure(EntityTypeBuilder<DocumentSequence> builder)
    {
        builder.HasKey(s => s.Series);
        builder.Property(s => s.Series).HasConversion<string>();
        builder.Property(s => s.Version).IsConcurrencyToken();

        // One counter row per series exists from the start, so sends never race to create it.
        builder.HasData(Enum.GetValues<DocumentSeries>()
            .Select(series => new DocumentSequence { Series = series, LastValue = 0, Version = Guid.Empty }));
    }
}
