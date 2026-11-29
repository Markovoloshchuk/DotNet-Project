using Duende.IdentityServer.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Platform.IdentityServer.Data;
using Platform.IdentityServer.Models;

namespace Platform.IdentityServer.Controllers;

[AllowAnonymous]
[Route("account")]
public sealed class AccountController : Controller
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly RoleManager<IdentityRole> _roleManager;
    private readonly IIdentityServerInteractionService _interaction;

    public AccountController(
        UserManager<ApplicationUser> userManager,
        SignInManager<ApplicationUser> signInManager,
        RoleManager<IdentityRole> roleManager,
        IIdentityServerInteractionService interaction)
    {
        _userManager = userManager;
        _signInManager = signInManager;
        _roleManager = roleManager;
        _interaction = interaction;
    }

    [HttpGet("login")]
    public IActionResult Login(string? returnUrl)
    {
        if (!IsValidReturnUrl(returnUrl))
        {
            return BadRequest("Invalid return URL.");
        }

        return View(new LoginViewModel
        {
            ReturnUrl = returnUrl
        });
    }

    [HttpPost("login")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(
        LoginViewModel model)
    {
        if (!IsValidReturnUrl(model.ReturnUrl))
        {
            return BadRequest("Invalid return URL.");
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        // Support both username and email login.
        var user =
            await _userManager.FindByNameAsync(model.UserName)
            ?? await _userManager.FindByEmailAsync(model.UserName);

        if (user is null)
        {
            ModelState.AddModelError(
                string.Empty,
                "Invalid username or password.");

            return View(model);
        }

        var result = await _signInManager
            .PasswordSignInAsync(
                user,
                model.Password,
                model.RememberLogin,
                lockoutOnFailure: true);

        if (result.IsLockedOut)
        {
            ModelState.AddModelError(
                string.Empty,
                "Account is temporarily locked.");

            return View(model);
        }

        if (!result.Succeeded)
        {
            ModelState.AddModelError(
                string.Empty,
                "Invalid username or password.");

            return View(model);
        }

        return RedirectToReturnUrl(model.ReturnUrl);
    }

    [HttpGet("register")]
    public IActionResult Register(string? returnUrl)
    {
        if (!IsValidReturnUrl(returnUrl))
        {
            return BadRequest("Invalid return URL.");
        }

        return View(new RegisterViewModel
        {
            ReturnUrl = returnUrl
        });
    }

    [HttpPost("register")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(
        RegisterViewModel model)
    {
        if (!IsValidReturnUrl(model.ReturnUrl))
        {
            return BadRequest("Invalid return URL.");
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        if (await _userManager.FindByEmailAsync(model.Email) is not null)
        {
            ModelState.AddModelError(
                nameof(model.Email),
                "This email address is already registered.");

            return View(model);
        }

        if (await _userManager.FindByNameAsync(model.UserName) is not null)
        {
            ModelState.AddModelError(
                nameof(model.UserName),
                "This username is already taken.");

            return View(model);
        }

        var user = new ApplicationUser
        {
            UserName = model.UserName.Trim(),
            Email = model.Email.Trim(),
            CreatedAtUtc = DateTime.UtcNow
        };

        var createResult = await _userManager.CreateAsync(
            user,
            model.Password);

        if (!createResult.Succeeded)
        {
            AddIdentityErrors(createResult);

            return View(model);
        }

        if (await _roleManager.RoleExistsAsync("User"))
        {
            var roleResult = await _userManager.AddToRoleAsync(
                user,
                "User");

            if (!roleResult.Succeeded)
            {
                await _userManager.DeleteAsync(user);

                AddIdentityErrors(roleResult);

                return View(model);
            }
        }

        await _signInManager.SignInAsync(
            user,
            isPersistent: false);

        return RedirectToReturnUrl(model.ReturnUrl);
    }

    [HttpGet("logout")]
    public async Task<IActionResult> Logout(
        string? logoutId)
    {
        var logoutContext =
            await _interaction.GetLogoutContextAsync(
                logoutId,
                HttpContext.RequestAborted);

        return View(new LogoutViewModel
        {
            LogoutId = logoutId,
            ClientName = logoutContext?.ClientId
        });
    }

    [HttpPost("logout")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout(
        LogoutViewModel model)
    {
        var logoutContext =
            await _interaction.GetLogoutContextAsync(
                model.LogoutId,
                HttpContext.RequestAborted);

        await _signInManager.SignOutAsync();

        return View(
            "LoggedOut",
            new LoggedOutViewModel
            {
                ClientName = logoutContext?.ClientId,
                PostLogoutRedirectUri =
                    logoutContext?.PostLogoutRedirectUri,
                SignOutIframeUrl =
                    logoutContext?.SignOutIFrameUrl
            });
    }

    private bool IsValidReturnUrl(string? returnUrl)
    {
        return string.IsNullOrWhiteSpace(returnUrl) ||
               _interaction.IsValidReturnUrl(returnUrl) ||
               Url.IsLocalUrl(returnUrl);
    }

    private IActionResult RedirectToReturnUrl(
        string? returnUrl)
    {
        if (!string.IsNullOrWhiteSpace(returnUrl) &&
            (_interaction.IsValidReturnUrl(returnUrl) ||
             Url.IsLocalUrl(returnUrl)))
        {
            return Redirect(returnUrl);
        }

        return RedirectToAction(
            "Index",
            "Home")!;
    }

    private void AddIdentityErrors(IdentityResult result)
    {
        foreach (var error in result.Errors)
        {
            ModelState.AddModelError(
                string.Empty,
                error.Description);
        }
    }
}