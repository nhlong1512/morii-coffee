using Hangfire;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using MoriiCoffee.Application.BackgroundJobs;
using MoriiCoffee.Domain.SeedWork.Command;
using MoriiCoffee.Domain.Shared.Settings;
using System.Text;
using UserEntity = MoriiCoffee.Domain.Aggregates.UserAggregate.User;

namespace MoriiCoffee.Application.Commands.Auth.ForgotPassword;

/// <summary>
/// Enqueues a background job to send a password reset email if the account exists.
/// Always returns true to avoid email enumeration. Uses Hangfire for durable retry
/// so password reset emails are never lost on transient Brevo failures.
/// </summary>
public class ForgotPasswordCommandHandler : ICommandHandler<ForgotPasswordCommand, bool>
{
    private readonly UserManager<UserEntity> _userManager;
    private readonly IBackgroundJobClient _backgroundJobClient;
    private readonly EmailSettings _emailSettings;

    public ForgotPasswordCommandHandler(
        UserManager<UserEntity> userManager,
        IBackgroundJobClient backgroundJobClient,
        EmailSettings emailSettings)
    {
        _userManager = userManager;
        _backgroundJobClient = backgroundJobClient;
        _emailSettings = emailSettings;
    }

    public async Task<bool> Handle(ForgotPasswordCommand request, CancellationToken cancellationToken)
    {
        var user = await _userManager.FindByEmailAsync(request.Email);
        if (user is null) {
            return true;
        }

        var token = await _userManager.GeneratePasswordResetTokenAsync(user);
        var tokenEncoded = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
        var emailEncoded = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(user.Email!));

        var resetUrl = $"{_emailSettings.ResetPasswordBaseUrl}?token={tokenEncoded}&email={emailEncoded}";

        _backgroundJobClient.Enqueue<SendPasswordResetEmailJob>(
            j => j.ExecuteAsync(user.Email!, resetUrl));

        return true;
    }
}
