using MoriiCoffee.Domain.SeedWork.Outbox;

namespace MoriiCoffee.Domain.Repositories;

/// <summary>
/// Repository for outbox message persistence and retrieval.
/// All mutations are staged in the DbContext — callers must invoke IUnitOfWork.CommitAsync to persist.
/// </summary>
public interface IOutboxMessageRepository
{
    /// <summary>Stage a new outbox message for insertion.</summary>
    Task AddAsync(OutboxMessage message);

    /// <summary>
    /// Fetch the oldest unprocessed messages (ProcessedAt IS NULL) up to the batch size.
    /// Orders by OccurredOnUtc ascending to process events in creation order.
    /// </summary>
    Task<List<OutboxMessage>> GetUnprocessedBatchAsync(int batchSize, CancellationToken cancellationToken = default);
}
