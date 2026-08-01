using MediatR;
using MoriiCoffee.Application.SeedWork.Abstractions;
using MoriiCoffee.Domain.Aggregates.UserAggregate.Events;

namespace MoriiCoffee.Application.EventHandlers.User;

/// <summary>
/// Domain event handler that sends a welcome email to a newly registered user.
/// Replaces the previous fire-and-forget email calls in SignUpCommandHandler and
/// ExternalLoginCallbackCommandHandler, ensuring proper error handling and async/await.
/// </summary>
public class UserRegisteredDomainEventHandler : INotificationHandler<UserRegisteredDomainEvent>
{
    private readonly IEmailService _emailService;

    public UserRegisteredDomainEventHandler(IEmailService emailService)
    {
        _emailService = emailService ?? throw new ArgumentNullException(nameof(emailService));
    }

    public Task Handle(UserRegisteredDomainEvent notification, CancellationToken cancellationToken)
    {
        return _emailService.SendWelcomeEmailAsync(notification.Email, notification.UserName);
    }
}
