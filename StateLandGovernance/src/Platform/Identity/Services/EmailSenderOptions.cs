namespace StateLandGovernance.Identity.Services;

public sealed class EmailSenderOptions
{
    public const string SectionName = "Identity:Email";

    public string FromAddress { get; set; } = "no-reply@localhost";
    public string FromName { get; set; } = "State Land Governance";
    public string WebBaseUrl { get; set; } = "http://localhost:3000";
    public bool UseSmtp { get; set; }
    public string? SmtpHost { get; set; }
    public int SmtpPort { get; set; } = 587;
    public bool SmtpUseSsl { get; set; } = true;
    public string? SmtpUsername { get; set; }
    public string? SmtpPassword { get; set; }
}