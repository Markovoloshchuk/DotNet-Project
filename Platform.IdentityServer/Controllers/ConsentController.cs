using Duende.IdentityServer.Models;
using Duende.IdentityServer.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Platform.IdentityServer.Models;

namespace Platform.IdentityServer.Controllers;

[AllowAnonymous]
[Route("consent")]
public sealed class ConsentController : Controller
{
    private readonly IIdentityServerInteractionService _interaction;

    public ConsentController(
        IIdentityServerInteractionService interaction)
    {
        _interaction = interaction;
    }

    [HttpGet("")]
    public async Task<IActionResult> Index(
        string returnUrl)
    {
        var authorizationRequest =
            await _interaction.GetAuthorizationContextAsync(
                returnUrl,
                HttpContext.RequestAborted);

        if (authorizationRequest is null)
        {
            return BadRequest("Invalid authorization request.");
        }

        var requestedScopes =
            authorizationRequest.ValidatedResources
                .RawScopeValues
                .ToArray();

        return View(new ConsentViewModel
        {
            ClientName =
                authorizationRequest.Client.ClientName
                ?? authorizationRequest.Client.ClientId,

            ReturnUrl = returnUrl,

            RequestedScopes = requestedScopes
        });
    }

    [HttpPost("")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Index(
        ConsentInputModel model)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest("Invalid consent request.");
        }

        var authorizationRequest =
            await _interaction.GetAuthorizationContextAsync(
                model.ReturnUrl,
                HttpContext.RequestAborted);

        if (authorizationRequest is null)
        {
            return BadRequest("Invalid authorization request.");
        }

        var requestedScopes =
            authorizationRequest.ValidatedResources
                .RawScopeValues;

        // A client may only consent to scopes that were requested.
        var selectedScopes = (model.Scopes ?? [])
            .Intersect(
                requestedScopes,
                StringComparer.Ordinal)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        // Explicitly deny the authorization request.
        if (!model.AllowAccess)
        {
            await _interaction.DenyAuthenticationAsync(
                authorizationRequest,
                InteractionError.AccessDenied,
                HttpContext.RequestAborted,
                errorDescription:
                    "The user denied the authorization request.");

            return Redirect(model.ReturnUrl);
        }

        // Grant only the scopes selected by the user.
        var consentResponse = new ConsentResponse
        {
            ScopesValuesConsented = selectedScopes,
            RememberConsent = model.RememberConsent
        };

        await _interaction.GrantConsentAsync(
            authorizationRequest,
            consentResponse,
            HttpContext.RequestAborted);

        return Redirect(model.ReturnUrl);
    }
}