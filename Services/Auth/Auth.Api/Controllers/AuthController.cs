using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Auth.Api.Configuration;
using Auth.Api.Data;
using Auth.Api.Models;
using Auth.Api.Models.Requests;
using Auth.Api.Models.Responses;
using Auth.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Auth.Api.Controllers;

[ApiController]
[Route("auth")]
public sealed class AuthController : ControllerBase
{
    private const string RefreshTokenCookieName = "refreshToken";
    private const string UserRole = "User";

    private readonly UserManager<ApplicationUser> _userManager;
    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly RoleManager<IdentityRole> _roleManager;
    private readonly AuthDbContext _dbContext;
    private readonly IJwtTokenService _jwtTokenService;
    private readonly IAppEmailSender _emailSender;
    private readonly EmailOptions _emailOptions;
    private readonly ILogger<AuthController> _logger;

    public AuthController(
        UserManager<ApplicationUser> userManager,
        SignInManager<ApplicationUser> signInManager,
        RoleManager<IdentityRole> roleManager,
        AuthDbContext dbContext,
        IJwtTokenService jwtTokenService,
        IAppEmailSender emailSender,
        IOptions<EmailOptions> emailOptions,
        ILogger<AuthController> logger)
    {
        _userManager = userManager;
        _signInManager = signInManager;
        _roleManager = roleManager;
        _dbContext = dbContext;
        _jwtTokenService = jwtTokenService;
        _emailSender = emailSender;
        _emailOptions = emailOptions.Value;
        _logger = logger;
    }

    // POST /auth/register
    [AllowAnonymous]
    [HttpPost("register")]
    public async Task<IActionResult> Register(
        [FromBody] RegisterRequest request)
    {
        var email = request.Email.Trim();
        var userName = request.UserName.Trim();

        if (await _userManager.FindByEmailAsync(email) is not null)
        {
            return Conflict(new
            {
                message = "An account with this email already exists."
            });
        }

        if (await _userManager.FindByNameAsync(userName) is not null)
        {
            return Conflict(new
            {
                message = "This username is already taken."
            });
        }

        if (!await _roleManager.RoleExistsAsync(UserRole))
        {
            return Problem(
                title: "User role is not initialized.",
                statusCode: StatusCodes.Status500InternalServerError);
        }

        var user = new ApplicationUser
        {
            UserName = userName,
            Email = email
        };

        var createResult = await _userManager.CreateAsync(
            user,
            request.Password);

        if (!createResult.Succeeded)
        {
            return IdentityValidationProblem(createResult);
        }

        var roleResult = await _userManager.AddToRoleAsync(
            user,
            UserRole);

        if (!roleResult.Succeeded)
        {
            await _userManager.DeleteAsync(user);

            return Problem(
                title: "Unable to assign the default user role.",
                statusCode: StatusCodes.Status500InternalServerError);
        }

        var confirmationEmailSent = false;

        try
        {
            await SendEmailConfirmationAsync(
                user,
                HttpContext.RequestAborted);

            confirmationEmailSent = true;
        }
        catch (OperationCanceledException)
            when (HttpContext.RequestAborted.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "Could not send confirmation email to user {UserId}.",
                user.Id);
        }

        return StatusCode(
            StatusCodes.Status201Created,
            new
            {
                userId = user.Id,
                email = user.Email,
                userName = user.UserName,
                emailConfirmed = user.EmailConfirmed,
                confirmationEmailSent,
                message = confirmationEmailSent
                    ? "Account created. Check your email to confirm the address."
                    : "Account created, but the confirmation email could not be sent. Request a new confirmation email later."
            });
    }

    // POST /auth/login
    [AllowAnonymous]
    [HttpPost("login")]
    public async Task<IActionResult> Login(
        [FromBody] LoginRequest request)
    {
        var user = await _userManager.FindByEmailAsync(
            request.Email.Trim());

        if (user is null)
        {
            return Unauthorized(new
            {
                message = "Invalid credentials or email confirmation is pending."
            });
        }

        var signInResult =
            await _signInManager.CheckPasswordSignInAsync(
                user,
                request.Password,
                lockoutOnFailure: true);

        if (signInResult.IsLockedOut)
        {
            return StatusCode(
                StatusCodes.Status423Locked,
                new
                {
                    message = "Account is temporarily locked."
                });
        }

        if (!signInResult.Succeeded)
        {
            return Unauthorized(new
            {
                message = "Invalid credentials or email confirmation is pending."
            });
        }

        var tokenPair = await _jwtTokenService.CreateTokenPairAsync(
            user,
            GetIpAddress(),
            HttpContext.RequestAborted);

        SetRefreshTokenCookie(tokenPair);

        return Ok(new AccessTokenResponse(
            tokenPair.AccessToken,
            "Bearer",
            tokenPair.AccessTokenExpiresAtUtc));
    }

    // POST /auth/refresh-token
    [AllowAnonymous]
    [HttpPost("refresh-token")]
    public async Task<IActionResult> RefreshToken()
    {
        var refreshToken = Request.Cookies[RefreshTokenCookieName];

        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return Unauthorized(new
            {
                message = "Refresh token is missing."
            });
        }

        var tokenPair = await _jwtTokenService.RefreshTokenAsync(
            refreshToken,
            GetIpAddress(),
            HttpContext.RequestAborted);

        if (tokenPair is null)
        {
            ClearRefreshTokenCookie();

            return Unauthorized(new
            {
                message = "Refresh token is invalid, expired or revoked."
            });
        }

        SetRefreshTokenCookie(tokenPair);

        return Ok(new AccessTokenResponse(
            tokenPair.AccessToken,
            "Bearer",
            tokenPair.AccessTokenExpiresAtUtc));
    }

    // POST /auth/verify-email
    [AllowAnonymous]
    [HttpPost("verify-email")]
    public async Task<IActionResult> VerifyEmail(
        [FromBody] VerifyEmailRequest request)
    {
        return await CompleteEmailVerificationAsync(
            request.UserId,
            request.Token);
    }

    // GET /auth/verify-email?userId=...&token=...
    // Used by the confirmation link sent through email.
    [AllowAnonymous]
    [HttpGet("verify-email")]
    public async Task<IActionResult> VerifyEmailFromLink(
        [FromQuery] string? userId,
        [FromQuery] string? token)
    {
        return await CompleteEmailVerificationAsync(
            userId,
            token);
    }

    // POST /auth/resend-verification
    [AllowAnonymous]
    [HttpPost("resend-verification")]
    public async Task<IActionResult> ResendVerification(
        [FromBody] ResendVerificationRequest request)
    {
        var user = await _userManager.FindByEmailAsync(
            request.Email.Trim());

        if (user is not null && !user.EmailConfirmed)
        {
            try
            {
                await SendEmailConfirmationAsync(
                    user,
                    HttpContext.RequestAborted);
            }
            catch (OperationCanceledException)
                when (HttpContext.RequestAborted.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                _logger.LogError(
                    exception,
                    "Could not resend confirmation email to user {UserId}.",
                    user.Id);
            }
        }

        // Do not disclose whether the email is registered.
        return Accepted(new
        {
            message =
                "If an unconfirmed account exists for this email, a confirmation message will be sent."
        });
    }

    // POST /auth/forgot-password
    [AllowAnonymous]
    [HttpPost("forgot-password")]
    public async Task<IActionResult> ForgotPassword(
        [FromBody] ForgotPasswordRequest request)
    {
        var user = await _userManager.FindByEmailAsync(
            request.Email.Trim());

        if (user is not null && user.EmailConfirmed)
        {
            try
            {
                await SendPasswordResetEmailAsync(
                    user,
                    HttpContext.RequestAborted);
            }
            catch (OperationCanceledException)
                when (HttpContext.RequestAborted.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                _logger.LogError(
                    exception,
                    "Could not send password reset email to user {UserId}.",
                    user.Id);
            }
        }

        // Do not disclose whether the email is registered or confirmed.
        return Accepted(new
        {
            message =
                "If a confirmed account exists for this email, password reset instructions will be sent."
        });
    }

    // POST /auth/reset-password
    [AllowAnonymous]
    [HttpPost("reset-password")]
    public async Task<IActionResult> ResetPassword(
        [FromBody] ResetPasswordRequest request)
    {
        if (!TryDecodeIdentityToken(request.Token, out var decodedToken))
        {
            return BadRequest(new
            {
                message = "The password reset token is invalid or expired."
            });
        }

        var user = await _userManager.FindByIdAsync(request.UserId);

        if (user is null)
        {
            return BadRequest(new
            {
                message = "The password reset token is invalid or expired."
            });
        }

        var resetResult = await _userManager.ResetPasswordAsync(
            user,
            decodedToken,
            request.NewPassword);

        if (!resetResult.Succeeded)
        {
            return IdentityValidationProblem(resetResult);
        }

        // Invalidate other outstanding Identity tokens.
        var stampResult =
            await _userManager.UpdateSecurityStampAsync(user);

        if (!stampResult.Succeeded)
        {
            return IdentityValidationProblem(stampResult);
        }

        // Revoke every refresh token belonging to this user.
        await _jwtTokenService.RevokeAllRefreshTokensAsync(
            user.Id,
            GetIpAddress(),
            HttpContext.RequestAborted);

        ClearRefreshTokenCookie();

        return NoContent();
    }

    // POST /auth/change-password
    [Authorize]
    [HttpPost("change-password")]
    public async Task<IActionResult> ChangePassword(
        [FromBody] ChangePasswordRequest request)
    {
        var userId = GetCurrentUserId();

        if (string.IsNullOrWhiteSpace(userId))
        {
            return Unauthorized();
        }

        var user = await _userManager.FindByIdAsync(userId);

        if (user is null)
        {
            return Unauthorized();
        }

        var changeResult = await _userManager.ChangePasswordAsync(
            user,
            request.CurrentPassword,
            request.NewPassword);

        if (!changeResult.Succeeded)
        {
            return IdentityValidationProblem(changeResult);
        }

        // Invalidate outstanding Identity tokens.
        var stampResult =
            await _userManager.UpdateSecurityStampAsync(user);

        if (!stampResult.Succeeded)
        {
            return IdentityValidationProblem(stampResult);
        }

        // Require the user to authenticate again on all devices.
        await _jwtTokenService.RevokeAllRefreshTokensAsync(
            user.Id,
            GetIpAddress(),
            HttpContext.RequestAborted);

        ClearRefreshTokenCookie();

        return NoContent();
    }

    // POST /auth/revoke-token
    [Authorize]
    [HttpPost("revoke-token")]
    public async Task<IActionResult> RevokeToken()
    {
        await RevokeCurrentUserRefreshTokenAsync();

        return NoContent();
    }

    // POST /auth/logout
    [Authorize]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        await RevokeCurrentUserRefreshTokenAsync();

        return NoContent();
    }

    private async Task<IActionResult> CompleteEmailVerificationAsync(
        string? userId,
        string? encodedToken)
    {
        if (string.IsNullOrWhiteSpace(userId) ||
            string.IsNullOrWhiteSpace(encodedToken))
        {
            return BadRequest(new
            {
                message = "User ID and confirmation token are required."
            });
        }

        var user = await _userManager.FindByIdAsync(userId);

        if (user is null)
        {
            return BadRequest(new
            {
                message = "The email confirmation token is invalid or expired."
            });
        }

        if (user.EmailConfirmed)
        {
            return Ok(new
            {
                message = "Email address has already been confirmed."
            });
        }

        if (!TryDecodeIdentityToken(encodedToken, out var decodedToken))
        {
            return BadRequest(new
            {
                message = "The email confirmation token is invalid or expired."
            });
        }

        var confirmationResult =
            await _userManager.ConfirmEmailAsync(
                user,
                decodedToken);

        if (!confirmationResult.Succeeded)
        {
            return BadRequest(new
            {
                message = "The email confirmation token is invalid or expired."
            });
        }

        // Changing the security stamp invalidates other confirmation tokens.
        var stampResult =
            await _userManager.UpdateSecurityStampAsync(user);

        if (!stampResult.Succeeded)
        {
            return IdentityValidationProblem(stampResult);
        }

        await _jwtTokenService.RevokeAllRefreshTokensAsync(
            user.Id,
            GetIpAddress(),
            HttpContext.RequestAborted);

        return Ok(new
        {
            userId = user.Id,
            email = user.Email,
            emailConfirmed = user.EmailConfirmed,
            message = "Email address confirmed successfully."
        });
    }

    private async Task SendEmailConfirmationAsync(
        ApplicationUser user,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(user.Email))
        {
            throw new InvalidOperationException(
                "The user does not have an email address.");
        }

        var token =
            await _userManager.GenerateEmailConfirmationTokenAsync(user);

        var encodedToken = WebEncoders.Base64UrlEncode(
            Encoding.UTF8.GetBytes(token));

        var verificationUrl = BuildEmailUrl(
            _emailOptions.ConfirmationPath,
            user.Id,
            encodedToken);

        var safeUrl = HtmlEncoder.Default.Encode(verificationUrl);
        var safeUserName = HtmlEncoder.Default.Encode(
            user.UserName ?? user.Email);

        var htmlBody = $"""
            <!DOCTYPE html>
            <html lang="en">
            <head>
                <meta charset="utf-8">
                <title>Confirm your email</title>
            </head>
            <body>
                <h2>Welcome to Arnika!</h2>
                <p>Hello {safeUserName},</p>
                <p>Please confirm your email address by opening the link below:</p>
                <p>
                    <a href="{safeUrl}">Confirm email address</a>
                </p>
                <p>This link expires in one hour.</p>
                <p>If you did not create this account, you can ignore this message.</p>
            </body>
            </html>
            """;

        var plainTextBody = $"""
            Welcome to Arnika!

            Please confirm your email address by opening this link:

            {verificationUrl}

            This link expires in one hour.

            If you did not create this account, you can ignore this message.
            """;

        await _emailSender.SendEmailAsync(
            user.Email,
            "Confirm your email address",
            htmlBody,
            plainTextBody,
            cancellationToken);
    }

    private async Task SendPasswordResetEmailAsync(
        ApplicationUser user,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(user.Email))
        {
            throw new InvalidOperationException(
                "The user does not have an email address.");
        }

        var token =
            await _userManager.GeneratePasswordResetTokenAsync(user);

        var encodedToken = WebEncoders.Base64UrlEncode(
            Encoding.UTF8.GetBytes(token));

        var resetUrl = BuildEmailUrl(
            _emailOptions.PasswordResetPath,
            user.Id,
            encodedToken);

        var safeUrl = HtmlEncoder.Default.Encode(resetUrl);
        var safeUserName = HtmlEncoder.Default.Encode(
            user.UserName ?? user.Email);

        var htmlBody = $"""
            <!DOCTYPE html>
            <html lang="en">
            <head>
                <meta charset="utf-8">
                <title>Reset your password</title>
            </head>
            <body>
                <h2>Password reset request</h2>
                <p>Hello {safeUserName},</p>
                <p>A request was made to reset your password.</p>
                <p>
                    <a href="{safeUrl}">Reset password</a>
                </p>
                <p>This link expires in one hour and can be used only once.</p>
                <p>If you did not request a password reset, you can ignore this message.</p>
            </body>
            </html>
            """;

        var plainTextBody = $"""
            Password reset request

            A request was made to reset your password.

            Open the following link to continue:

            {resetUrl}

            This link expires in one hour and can be used only once.

            If you did not request a password reset, you can ignore this message.
            """;

        await _emailSender.SendEmailAsync(
            user.Email,
            "Reset your password",
            htmlBody,
            plainTextBody,
            cancellationToken);
    }

    private string BuildEmailUrl(
        string path,
        string userId,
        string encodedToken)
    {
        var endpoint =
            $"{_emailOptions.PublicBaseUrl.TrimEnd('/')}/{path.TrimStart('/')}";

        return QueryHelpers.AddQueryString(
            endpoint,
            new Dictionary<string, string?>
            {
                ["userId"] = userId,
                ["token"] = encodedToken
            });
    }

    private static bool TryDecodeIdentityToken(
        string encodedToken,
        out string decodedToken)
    {
        decodedToken = string.Empty;

        try
        {
            decodedToken = Encoding.UTF8.GetString(
                WebEncoders.Base64UrlDecode(encodedToken));

            return !string.IsNullOrWhiteSpace(decodedToken);
        }
        catch (Exception exception)
            when (exception is FormatException or ArgumentException)
        {
            return false;
        }
    }

    private async Task RevokeCurrentUserRefreshTokenAsync()
    {
        var refreshToken = Request.Cookies[RefreshTokenCookieName];
        var userId = GetCurrentUserId();

        if (!string.IsNullOrWhiteSpace(refreshToken) &&
            !string.IsNullOrWhiteSpace(userId))
        {
            var tokenHash = Convert.ToHexString(
                SHA256.HashData(
                    Encoding.UTF8.GetBytes(refreshToken)));

            // A caller must not revoke another user's refresh token.
            var belongsToCurrentUser =
                await _dbContext.RefreshTokens
                    .AsNoTracking()
                    .AnyAsync(
                        token =>
                            token.TokenHash == tokenHash &&
                            token.UserId == userId,
                        HttpContext.RequestAborted);

            if (belongsToCurrentUser)
            {
                await _jwtTokenService.RevokeRefreshTokenAsync(
                    refreshToken,
                    GetIpAddress(),
                    HttpContext.RequestAborted);
            }
        }

        ClearRefreshTokenCookie();
    }

    private string? GetCurrentUserId()
    {
        return User.FindFirst("userId")?.Value ??
               User.FindFirst("sub")?.Value;
    }

    private void SetRefreshTokenCookie(TokenPair tokenPair)
    {
        var expiresAtUtc = DateTime.SpecifyKind(
            tokenPair.RefreshTokenExpiresAtUtc,
            DateTimeKind.Utc);

        Response.Cookies.Append(
            RefreshTokenCookieName,
            tokenPair.RefreshToken,
            new CookieOptions
            {
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.Strict,
                IsEssential = true,
                Path = "/auth",
                Expires = new DateTimeOffset(expiresAtUtc)
            });
    }

    private void ClearRefreshTokenCookie()
    {
        Response.Cookies.Delete(
            RefreshTokenCookieName,
            new CookieOptions
            {
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.Strict,
                Path = "/auth"
            });
    }

    private string? GetIpAddress()
    {
        return HttpContext.Connection.RemoteIpAddress?.ToString();
    }

    private IActionResult IdentityValidationProblem(
        IdentityResult result)
    {
        foreach (var error in result.Errors)
        {
            ModelState.AddModelError(
                error.Code,
                error.Description);
        }

        return ValidationProblem(ModelState);
    }
}