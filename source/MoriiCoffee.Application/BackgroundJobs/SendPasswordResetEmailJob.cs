using Hangfire;
using MoriiCoffee.Application.SeedWork.Abstractions;

namespace MoriiCoffee.Application.BackgroundJobs;

/// <summary>
/// Hangfire background job that sends a password reset email.
/// Provides durable retry logic independent of the command handler, ensuring
/// password reset emails are not lost on transient Brevo failures.
/// </summary>
public class SendPasswordResetEmailJob
{
    private readonly IEmailService _emailService;

    public SendPasswordResetEmailJob(IEmailService emailService)
    {
        _emailService = emailService ?? throw new ArgumentNullException(nameof(emailService));
    }

    /// <summary>
    /// Sends a password reset email with the reset URL.
    /// Retries 5 times with exponential backoff: 30s, 60s, 300s, 900s, 3600s.
    /// </summary>
    [AutomaticRetry(Attempts = 5, DelaysInSeconds = new[] { 30, 60, 300, 900, 3600 })]
    public Task ExecuteAsync(string email, string resetUrl)
    {
        return _emailService.SendPasswordResetEmailAsync(email, resetUrl);
    }
}
