using MoriiCoffee.Domain.SeedWork.DomainEvent;

namespace MoriiCoffee.Domain.Aggregates.UserAggregate.Events;

/// <summary>Raised when a new user successfully registers with email or external OAuth provider.</summary>
public sealed record UserRegisteredDomainEvent(Guid UserId, string Email, string UserName) : DomainEvent;
