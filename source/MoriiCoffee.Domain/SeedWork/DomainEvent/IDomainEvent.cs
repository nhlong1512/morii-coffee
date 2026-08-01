using MediatR;

namespace MoriiCoffee.Domain.SeedWork.DomainEvent;

/// <summary>Marker interface for all domain events. Provides metadata needed for outbox serialization and replay.</summary>
public interface IDomainEvent : INotification
{
    /// <summary>Unique event identifier (idempotency key for outbox processing).</summary>
    Guid Id { get; }

    /// <summary>UTC timestamp when the event was originally raised (domain time).</summary>
    DateTime OccurredOn { get; }
}
