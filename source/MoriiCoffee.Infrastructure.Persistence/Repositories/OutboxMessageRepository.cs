using Microsoft.EntityFrameworkCore;
using MoriiCoffee.Domain.Repositories;
using MoriiCoffee.Domain.SeedWork.Outbox;
using MoriiCoffee.Infrastructure.Persistence.Data;

namespace MoriiCoffee.Infrastructure.Persistence.Repositories;

/// <summary>
/// EF Core implementation of the outbox message repository.
/// Stages messages in the DbContext for transactional durability alongside aggregate mutations.
/// </summary>
public class OutboxMessageRepository : IOutboxMessageRepository
{
    private readonly ApplicationDbContext _context;

    public OutboxMessageRepository(ApplicationDbContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
    }

    /// <inheritdoc />
    public async Task AddAsync(OutboxMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        await _context.OutboxMessages.AddAsync(message);
    }

    /// <inheritdoc />
    public async Task<List<OutboxMessage>> GetUnprocessedBatchAsync(int batchSize, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);

        return await _context.OutboxMessages
            .Where(m => m.ProcessedAt == null)
            .OrderBy(m => m.OccurredOnUtc)
            .Take(batchSize)
            .ToListAsync(cancellationToken);
    }
}
