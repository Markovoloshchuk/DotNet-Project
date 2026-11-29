namespace Auth.Api.Services;

public interface IAppEmailSender
{
    Task SendEmailAsync(
        string recipientEmail,
        string subject,
        string htmlBody,
        string plainTextBody,
        CancellationToken cancellationToken = default);
}