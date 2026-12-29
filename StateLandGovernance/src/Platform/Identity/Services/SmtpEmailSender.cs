using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace StateLandGovernance.Identity.Services;

public sealed class SmtpEmailSender(IOptions<EmailSenderOptions> options, ILogger<SmtpEmailSender> logger) : IEmailSender
{
    public async Task SendAsync(string toEmail, string subject, string plainBody, string? htmlBody, CancellationToken ct = default)
    {
        var o = options.Value;
        if (string.IsNullOrWhiteSpace(o.SmtpHost))
        {
            logger.LogWarning("SMTP host not configured; email to {To} was not sent.", toEmail);
            return;
        }

        using var message = new MailMessage
        {
            From = new MailAddress(o.FromAddress, o.FromName),
            Subject = subject,
            Body = htmlBody ?? plainBody,
            IsBodyHtml = htmlBody != null,
        };
        if (htmlBody != null) message.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(plainBody, null, "text/plain"));
        message.To.Add(toEmail);

        using var client = new SmtpClient(o.SmtpHost, o.SmtpPort)
        {
            EnableSsl = o.SmtpUseSsl,
            DeliveryMethod = SmtpDeliveryMethod.Network,
        };
        if (!string.IsNullOrWhiteSpace(o.SmtpUsername))
        {
            client.Credentials = new NetworkCredential(o.SmtpUsername, o.SmtpPassword ?? "");
        }

        await client.SendMailAsync(message, ct);
    }
}