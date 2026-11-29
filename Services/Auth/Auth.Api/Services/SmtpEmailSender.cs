using Auth.Api.Configuration;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace Auth.Api.Services;

public sealed class SmtpEmailSender : IAppEmailSender
{
    private readonly EmailOptions _options;
    private readonly ILogger<SmtpEmailSender> _logger;

    public SmtpEmailSender(
        IOptions<EmailOptions> options,
        ILogger<SmtpEmailSender> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public async Task SendEmailAsync(
        string recipientEmail,
        string subject,
        string htmlBody,
        string plainTextBody,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_options.Host))
        {
            throw new InvalidOperationException(
                "SMTP host is not configured.");
        }

        if (_options.Port is < 1 or > 65535)
        {
            throw new InvalidOperationException(
                "SMTP port must be between 1 and 65535.");
        }

        if (string.IsNullOrWhiteSpace(_options.FromEmail))
        {
            throw new InvalidOperationException(
                "Sender email address is not configured.");
        }

        if (!Enum.TryParse<SecureSocketOptions>(
                _options.SocketOptions,
                ignoreCase: true,
                out var socketOptions))
        {
            throw new InvalidOperationException(
                $"Unsupported SMTP socket option: {_options.SocketOptions}");
        }

        if (!string.IsNullOrWhiteSpace(_options.Username) &&
            string.IsNullOrWhiteSpace(_options.Password))
        {
            throw new InvalidOperationException(
                "SMTP password is required when username is configured.");
        }

        var message = new MimeMessage();

        var senderName = string.IsNullOrWhiteSpace(_options.FromName)
            ? _options.FromEmail
            : _options.FromName;

        message.From.Add(
            new MailboxAddress(senderName, _options.FromEmail));

        message.To.Add(
            MailboxAddress.Parse(recipientEmail));

        message.Subject = subject;

        message.Body = new BodyBuilder
        {
            TextBody = plainTextBody,
            HtmlBody = htmlBody
        }.ToMessageBody();

        using var client = new SmtpClient();

        await client.ConnectAsync(
            _options.Host,
            _options.Port,
            socketOptions,
            cancellationToken);

        try
        {
            if (!string.IsNullOrWhiteSpace(_options.Username))
            {
                await client.AuthenticateAsync(
                    _options.Username,
                    _options.Password,
                    cancellationToken);
            }

            await client.SendAsync(
                message,
                cancellationToken);

            _logger.LogInformation(
                "Email sent successfully to {RecipientEmail}.",
                recipientEmail);
        }
        finally
        {
            if (client.IsConnected)
            {
                await client.DisconnectAsync(
                    quit: true,
                    CancellationToken.None);
            }
        }
    }
}