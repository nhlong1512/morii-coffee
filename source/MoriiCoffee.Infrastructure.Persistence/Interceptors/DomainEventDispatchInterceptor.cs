using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;
using MoriiCoffee.Domain.SeedWork.AggregateRoot;
using MoriiCoffee.Domain.SeedWork.DomainEvent;
using MoriiCoffee.Domain.SeedWork.Outbox;

namespace MoriiCoffee.Infrastructure.Persistence.Interceptors;

/// <summary>
/// EF Core interceptor that implements transactional outbox pattern for domain events.
/// Collects all domain events from aggregate roots during SaveChangesAsync and persists them
/// as OutboxMessage rows in the same transaction. Then publishes immediately via MediatR
/// for low-latency delivery. On handler failure, rows are left with ProcessedAt=null for
/// async retry by Hangfire's OutboxProcessorJob.
///
/// This ensures at-least-once delivery of events and covers all SaveChanges code paths:
/// UnitOfWork.CommitAsync, UnitOfWork.ExecuteInTransactionAsync, and UserManager auto-saves.
/// </summary>
public sealed class DomainEventDispatchInterceptor : SaveChangesInterceptor
{
    private readonly IPublisher _publisher;
    private readonly ILogger<DomainEventDispatchInterceptor> _logger;
    private List<IDomainEvent>? _domainEvents;

    public DomainEventDispatchInterceptor(IPublisher publisher, ILogger<DomainEventDispatchInterceptor> logger)
    {
        _publisher = publisher ?? throw new ArgumentNullException(nameof(publisher));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// Pre-save hook: collect domain events from aggregate roots, clear them from the entities,
    /// and persist as OutboxMessage rows in the same transaction for durability.
    /// </summary>
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        DbContext? dbContext = eventData.Context;

        if (dbContext != null)
        {
            // Collect all domain events from aggregate roots being added or modified
            var aggregateRoots = dbContext.ChangeTracker.Entries<IAggregateRoot>()
                .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
                .ToList();

            _domainEvents = new();
            foreach (var entry in aggregateRoots)
            {
                var events = entry.Entity.GetDomainEvents();
                if (events.Count > 0)
                {
                    _domainEvents.AddRange(events);

                    // Stage outbox messages for atomicity with aggregate mutation
                    foreach (var domainEvent in events)
                    {
                        var outboxMessage = OutboxMessage.Create(domainEvent);
                        dbContext.Set<OutboxMessage>().Add(outboxMessage);
                    }

                    entry.Entity.ClearDomainEvents();
                }
            }
        }

        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    /// <summary>
    /// Post-save hook (only reached on success): attempt immediate best-effort publication
    /// of domain events via MediatR. On success, mark outbox messages as processed.
    /// On failure, leave them for async retry by Hangfire.
    /// </summary>
    public override ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData,
        int result,
        CancellationToken cancellationToken = default)
    {
        if (_domainEvents != null && _domainEvents.Count > 0)
        {
            var eventsToPublish = new List<IDomainEvent>(_domainEvents);
            _domainEvents.Clear();
            _domainEvents = null;

            // Publish events sequentially to maintain order, mark successful ones as processed
            return PublishAndMarkEventsAsync(eventData.Context, eventsToPublish, cancellationToken);
        }

        _domainEvents = null;
        return new ValueTask<int>(result);
    }

    /// <summary>
    /// Failure hook: if SaveChanges fails, clear any collected events so they are never published
    /// for a failed save.
    /// </summary>
    public override Task SaveChangesFailedAsync(
        DbContextErrorEventData eventData,
        CancellationToken cancellationToken = default)
    {
        _domainEvents?.Clear();
        _domainEvents = null;

        return base.SaveChangesFailedAsync(eventData, cancellationToken);
    }

    private async ValueTask<int> PublishAndMarkEventsAsync(
        DbContext? dbContext,
        List<IDomainEvent> events,
        CancellationToken cancellationToken)
    {
        if (dbContext == null)
        {
            // Fallback: publish without marking (shouldn't happen in normal flow)
            foreach (var domainEvent in events)
            {
                await _publisher.Publish(domainEvent, cancellationToken);
            }
            return events.Count;
        }

        foreach (var domainEvent in events)
        {
            try
            {
                await _publisher.Publish(domainEvent, cancellationToken);

                // Mark as processed via ExecuteUpdateAsync (bypasses change tracker)
                await dbContext.Set<OutboxMessage>()
                    .Where(m => m.Id == domainEvent.Id)
                    .ExecuteUpdateAsync(
                        s => s.SetProperty(m => m.ProcessedAt, _ => DateTime.UtcNow),
                        cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    ex,
                    "Failed to publish domain event {EventId} ({EventType}); will retry via outbox processor.",
                    domainEvent.Id,
                    domainEvent.GetType().Name);

                // Best-effort: record the failure in the outbox message without throwing
                try
                {
                    await dbContext.Set<OutboxMessage>()
                        .Where(m => m.Id == domainEvent.Id)
                        .ExecuteUpdateAsync(
                            s => s
                                .SetProperty(m => m.RetryCount, m => m.RetryCount + 1)
                                .SetProperty(m => m.Error, _ => ex.Message),
                            cancellationToken);
                }
                catch (Exception logEx)
                {
                    _logger.LogError(logEx, "Failed to record outbox message error for {EventId}.", domainEvent.Id);
                }
                // Do not rethrow - the aggregate was successfully committed; let Hangfire handle retry
            }
        }

        return events.Count;
    }
}
