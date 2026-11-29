using System.Net.Http.Headers;
using Microsoft.AspNetCore.Http;

namespace Platform.ServiceDefaults.Authentication;

public sealed class BearerTokenDelegatingHandler
    : DelegatingHandler
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public BearerTokenDelegatingHandler(
        IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        // Preserve an explicitly configured Authorization header.
        if (request.Headers.Authorization is null)
        {
            var incomingAuthorization =
                _httpContextAccessor.HttpContext?
                    .Request.Headers["Authorization"]
                    .ToString();

            if (AuthenticationHeaderValue.TryParse(
                    incomingAuthorization,
                    out var authorizationHeader) &&
                string.Equals(
                    authorizationHeader.Scheme,
                    "Bearer",
                    StringComparison.OrdinalIgnoreCase))
            {
                request.Headers.Authorization = authorizationHeader;
            }
        }

        return base.SendAsync(request, cancellationToken);
    }
}