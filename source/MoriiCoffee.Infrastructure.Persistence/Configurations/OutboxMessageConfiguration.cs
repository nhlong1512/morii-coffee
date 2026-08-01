using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MoriiCoffee.Domain.SeedWork.Outbox;

namespace MoriiCoffee.Infrastructure.Persistence.Configurations;

/// <summary>EF Core configuration for the OutboxMessage audit/retry table.</summary>
public class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.HasIndex(m => new { m.ProcessedAt, m.OccurredOnUtc })
            .HasDatabaseName("IX_OutboxMessages_ProcessedAt_OccurredOnUtc")
            .IsDescending(true, false); // descending on ProcessedAt to put NULLs first
    }
}
