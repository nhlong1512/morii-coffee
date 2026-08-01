using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using MoriiCoffee.Domain.SeedWork.AggregateRoot;
using MoriiCoffee.Domain.SeedWork.DomainEvent;

namespace MoriiCoffee.Infrastructure.Persistence.Interceptors;

/// <summary>
/// EF Core interceptor that dispatches domain events after successful SaveChanges.
/// Collects all domain events from aggregate roots during SaveChangesAsync, publishes them via MediatR
/// after the database transaction commits, then clears the events from the aggregates.
/// This ensures events are only published when the persistence layer succeeds, and covers all SaveChanges
/// code paths: UnitOfWork.CommitAsync, UnitOfWork.ExecuteInTransactionAsync, and UserManager auto-saves.
/// </summary>
public sealed class DomainEventDispatchInterceptor : SaveChangesInterceptor
{
    private readonly IPublisher _publisher;
    private List<IDomainEvent>? _domainEvents;

    public DomainEventDispatchInterceptor(IPublisher publisher)
    {
        _publisher = publisher ?? throw new ArgumentNullException(nameof(publisher));
    }

    /// <summary>
    /// Pre-save hook: collect domain events from all aggregate roots and clear them from the entities
    /// so that a retry (from EF's EnableRetryOnFailure strategy) doesn't re-collect stale events.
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
                    entry.Entity.ClearDomainEvents();
                }
            }
        }

        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    /// <summary>
    /// Post-save hook (only reached on success): publish all collected domain events via MediatR,
    /// then reset the event list.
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

            // Publish events sequentially to maintain order
            return PublishEventsAsync(eventsToPublish, cancellationToken);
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

    private async ValueTask<int> PublishEventsAsync(List<IDomainEvent> events, CancellationToken cancellationToken)
    {
        foreach (var domainEvent in events)
        {
            await _publisher.Publish(domainEvent, cancellationToken);
        }

        return events.Count;
    }
}
