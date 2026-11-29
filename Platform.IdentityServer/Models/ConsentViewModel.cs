namespace Platform.IdentityServer.Models;

public sealed class ConsentViewModel
{
    public string ClientName { get; set; } = string.Empty;

    public string ReturnUrl { get; set; } = string.Empty;

    public IReadOnlyList<string> RequestedScopes { get; set; } =
        Array.Empty<string>();
}