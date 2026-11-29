using Duende.IdentityServer.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Platform.IdentityServer.Models;

namespace Platform.IdentityServer.Controllers;

[AllowAnonymous]
[Route("error")]
public sealed class ErrorController : Controller
{
    private readonly IIdentityServerInteractionService _interaction;

    public ErrorController(
        IIdentityServerInteractionService interaction)
    {
        _interaction = interaction;
    }

    [HttpGet("")]
    [HttpGet("index")]
    public async Task<IActionResult> Index(
        string? errorId)
    {
        var error = await _interaction.GetErrorContextAsync(
            errorId,
            HttpContext.RequestAborted);

        return View(new ErrorViewModel
        {
            Error = error?.Error,
            ErrorDescription = error?.ErrorDescription
        });
    }
}