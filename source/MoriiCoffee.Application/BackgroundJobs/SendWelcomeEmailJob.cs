using Hangfire;
using MoriiCoffee.Application.SeedWork.Abstractions;

namespace MoriiCoffee.Application.BackgroundJobs;

/// <summary>
/// Hangfire background job that sends a welcome email to a newly registered user.
/// Provides durable retry logic independent of the domain event handler, ensuring
/// emails are not lost on transient Brevo failures.
/// </summary>
public class SendWelcomeEmailJob
{
    private readonly IEmailService _emailService;

    public SendWelcomeEmailJob(IEmailService emailService)
    {
        _emailService = emailService ?? throw new ArgumentNullException(nameof(emailService));
    }

    /// <summary>
    /// Sends a welcome email to the newly registered user.
    /// Retries 5 times with exponential backoff: 30s, 60s, 300s, 900s, 3600s.
    /// </summary>
    [AutomaticRetry(Attempts = 5, DelaysInSeconds = new[] { 30, 60, 300, 900, 3600 })]
    public Task ExecuteAsync(string email, string userName)
    {
        return _emailService.SendWelcomeEmailAsync(email, userName);
    }
}
