using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json;
using MoriiCoffee.Domain.SeedWork.DomainEvent;
using MoriiCoffee.Domain.SeedWork.Entities;

namespace MoriiCoffee.Domain.SeedWork.Outbox;

/// <summary>
/// Represents a transactional outbox record for a domain event. Written atomically with the
/// aggregate mutation in the same transaction, then processed asynchronously by Hangfire.
/// Guarantees at-least-once delivery of domain events via MediatR handlers.
/// </summary>
[Table("OutboxMessages")]
public class OutboxMessage : EntityBase
{
    private OutboxMessage()
    {
    }

    /// <summary>Primary key — matches the domain event's own Id for idempotency.</summary>
    [Key]
    public Guid Id { get; private set; }

    /// <summary>Short type name of the domain event (e.g., "OrderPlacedDomainEvent").</summary>
    [Required]
    [MaxLength(200)]
    public string Type { get; private set; } = null!;

    /// <summary>JSON-serialized domain event payload.</summary>
    [Required]
    public string Payload { get; private set; } = null!;

    /// <summary>UTC timestamp when the event was originally raised.</summary>
    [Required]
    public DateTime OccurredOnUtc { get; private set; }

    /// <summary>UTC timestamp when the event was successfully processed by handlers, or null if pending/failed.</summary>
    public DateTime? ProcessedAt { get; private set; }

    /// <summary>Human-readable error message from the most recent failed dispatch attempt.</summary>
    [MaxLength(2000)]
    public string? Error { get; private set; }

    /// <summary>Count of failed dispatch attempts; incremented each time a handler throws.</summary>
    public int RetryCount { get; private set; }

    /// <summary>
    /// Factory to create an outbox message from a domain event.
    /// Serializes the event and captures its metadata for later deserialization/replay.
    /// </summary>
    public static OutboxMessage Create(IDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        var payload = JsonSerializer.Serialize(domainEvent, domainEvent.GetType(), new JsonSerializerOptions
        {
            WriteIndented = false,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        });

        return new OutboxMessage
        {
            Id = domainEvent.Id,
            Type = domainEvent.GetType().Name,
            Payload = payload,
            OccurredOnUtc = domainEvent.OccurredOn
        };
    }

    /// <summary>Mark this outbox message as successfully processed.</summary>
    public void MarkProcessed()
    {
        ProcessedAt = DateTime.UtcNow;
        Error = null;
    }

    /// <summary>Record a failed dispatch attempt.</summary>
    public void MarkFailed(string errorMessage)
    {
        RetryCount++;
        Error = string.IsNullOrWhiteSpace(errorMessage)
            ? null
            : errorMessage.Length > 2000
                ? errorMessage[..2000]
                : errorMessage;
    }
}
