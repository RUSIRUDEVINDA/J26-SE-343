namespace StateLandGovernance.Identity.Services;

public interface IEmailSender
{
    Task SendAsync(string toEmail, string subject, string plainBody, string? htmlBody, CancellationToken ct = default);
}