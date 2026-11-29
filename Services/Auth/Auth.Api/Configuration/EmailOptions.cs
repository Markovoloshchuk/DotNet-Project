namespace Auth.Api.Configuration;

public sealed class EmailOptions
{
    public const string SectionName = "Email";

    public string Host { get; set; } = string.Empty;

    public int Port { get; set; } = 587;

    public string Username { get; set; } = string.Empty;

    public string Password { get; set; } = string.Empty;

    public string FromEmail { get; set; } = string.Empty;

    public string FromName { get; set; } = "Arnika Auth";

    public string SocketOptions { get; set; } = "StartTls";

    // Public URL of the application that receives email links.
    public string PublicBaseUrl { get; set; } =
        "https://localhost:7201";

    // The verification URL is handled directly by Auth.Api.
    public string ConfirmationPath { get; set; } =
        "/auth/verify-email";

    // This path belongs to the client application's password-reset page.
    public string PasswordResetPath { get; set; } =
        "/reset-password";
}