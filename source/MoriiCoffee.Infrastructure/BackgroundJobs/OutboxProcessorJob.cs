using System.Text.Json;
using Hangfire;
using MediatR;
using Microsoft.Extensions.Logging;
using MoriiCoffee.Domain.Repositories;
using MoriiCoffee.Domain.SeedWork.DomainEvent;
using MoriiCoffee.Domain.SeedWork.Persistence;

namespace MoriiCoffee.Infrastructure.BackgroundJobs;

/// <summary>
/// Hangfire job that processes unprocessed outbox messages and retries failed event dispatches.
/// Runs on a 10-second recurring schedule to provide reliable, eventually-consistent delivery
/// of domain event side effects.
/// </summary>
public class OutboxProcessorJob
{
    private const int BatchSize = 20;

    private readonly IUnitOfWork _unitOfWork;
    private readonly IPublisher _publisher;
    private readonly ILogger<OutboxProcessorJob> _logger;

    public OutboxProcessorJob(
        IUnitOfWork unitOfWork,
        IPublisher publisher,
        ILogger<OutboxProcessorJob> logger)
    {
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        _publisher = publisher ?? throw new ArgumentNullException(nameof(publisher));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// Processes the oldest unprocessed outbox messages (batch of up to 20).
    /// For each message: deserialize the event, publish via MediatR, mark as processed on success.
    /// On handler failure: increment retry count and record the error, leaving ProcessedAt null.
    /// </summary>
    [DisableConcurrentExecution(timeoutInSeconds: 30)]
    public async Task ExecuteAsync(CancellationToken cancellationToken = default)
    {
        var messages = await _unitOfWork.OutboxMessages.GetUnprocessedBatchAsync(BatchSize, cancellationToken);
        if (messages.Count == 0)
        {
            _logger.LogDebug("No unprocessed outbox messages to process.");
            return;
        }

        _logger.LogInformation("Processing {Count} outbox messages.", messages.Count);

        var successCount = 0;
        var failureCount = 0;

        foreach (var message in messages)
        {
            try
            {
                // Resolve the event type and deserialize
                var eventType = DomainEventTypeRegistry.Resolve(message.Type)
                    ?? throw new InvalidOperationException(
                        $"Unknown domain event type '{message.Type}'. Ensure the event class exists in {nameof(MoriiCoffee.Domain)}.");

                var domainEvent = (IDomainEvent)JsonSerializer.Deserialize(message.Payload, eventType)!;

                // Publish the event via MediatR
                await _publisher.Publish(domainEvent, cancellationToken);

                // Mark as successfully processed
                message.MarkProcessed();
                successCount++;
            }
            catch (Exception ex)
            {
                message.MarkFailed(ex.Message);
                failureCount++;

                _logger.LogWarning(
                    ex,
                    "Outbox message {MessageId} ({EventType}) failed; retry {RetryCount}.",
                    message.Id,
                    message.Type,
                    message.RetryCount);
            }
        }

        // Batch commit all state changes
        await _unitOfWork.CommitAsync();

        _logger.LogInformation(
            "Outbox processing complete: {SuccessCount} succeeded, {FailureCount} failed.",
            successCount,
            failureCount);
    }
}
