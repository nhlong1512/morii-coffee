using Hangfire;
using MediatR;
using MoriiCoffee.Application.BackgroundJobs;
using MoriiCoffee.Domain.Aggregates.UserAggregate.Events;

namespace MoriiCoffee.Application.EventHandlers.User;

/// <summary>
/// Domain event handler that enqueues a background job to send a welcome email to a newly registered user.
/// Decouples email sending from the outbox event processing, providing durable retry logic and visibility
/// in the Hangfire UI. If Brevo is temporarily down, the job retries on a schedule (30s, 60s, 300s, 900s, 3600s)
/// rather than silently disappearing.
/// </summary>
public class UserRegisteredDomainEventHandler : INotificationHandler<UserRegisteredDomainEvent>
{
    private readonly IBackgroundJobClient _backgroundJobClient;

    public UserRegisteredDomainEventHandler(IBackgroundJobClient backgroundJobClient)
    {
        _backgroundJobClient = backgroundJobClient ?? throw new ArgumentNullException(nameof(backgroundJobClient));
    }

    public Task Handle(UserRegisteredDomainEvent notification, CancellationToken cancellationToken)
    {
        _backgroundJobClient.Enqueue<SendWelcomeEmailJob>(
            j => j.ExecuteAsync(notification.Email, notification.UserName));
        return Task.CompletedTask;
    }
}
