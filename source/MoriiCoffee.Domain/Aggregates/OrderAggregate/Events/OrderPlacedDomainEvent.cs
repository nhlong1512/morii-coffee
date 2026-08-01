using MoriiCoffee.Domain.SeedWork.DomainEvent;

namespace MoriiCoffee.Domain.Aggregates.OrderAggregate.Events;

/// <summary>Raised when a new order is created and placed in the system.</summary>
public sealed record OrderPlacedDomainEvent(
    Guid OrderId,
    Guid UserId,
    string OrderNumber,
    decimal Total) : DomainEvent;
