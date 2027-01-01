using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace StateLandGovernance.Identity.Services;

/// <summary>Development default: writes verification links to logs instead of SMTP.</summary>
public sealed class LoggingEmailSender(ILogger<LoggingEmailSender> logger, IOptions<EmailSenderOptions> options) : IEmailSender
{
    public Task SendAsync(string toEmail, string subject, string plainBody, string? htmlBody, CancellationToken ct = default)
    {
        logger.LogInformation(
            "Email to {To} (from {From}): {Subject}\n{Body}",
            toEmail,
            options.Value.FromAddress,
            subject,
            plainBody);
        return Task.CompletedTask;
    }
}