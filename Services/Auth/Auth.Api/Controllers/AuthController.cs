using System.Security.Cryptography;
using System.Text;
using Auth.Api.Data;
using Auth.Api.Models;
using Auth.Api.Models.Requests;
using Auth.Api.Models.Responses;
using Auth.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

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

    public AuthController(
        UserManager<ApplicationUser> userManager,
        SignInManager<ApplicationUser> signInManager,
        RoleManager<IdentityRole> roleManager,
        AuthDbContext dbContext,
        IJwtTokenService jwtTokenService)
    {
        _userManager = userManager;
        _signInManager = signInManager;
        _roleManager = roleManager;
        _dbContext = dbContext;
        _jwtTokenService = jwtTokenService;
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

        return StatusCode(
            StatusCodes.Status201Created,
            new
            {
                userId = user.Id,
                email = user.Email,
                userName = user.UserName,
                emailConfirmed = user.EmailConfirmed,
                message =
                    "Account created. Email confirmation is required before sign-in."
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

    private async Task RevokeCurrentUserRefreshTokenAsync()
    {
        var refreshToken = Request.Cookies[RefreshTokenCookieName];

        var userId =
            User.FindFirst("userId")?.Value ??
            User.FindFirst("sub")?.Value;

        if (!string.IsNullOrWhiteSpace(refreshToken) &&
            !string.IsNullOrWhiteSpace(userId))
        {
            var tokenHash = Convert.ToHexString(
                SHA256.HashData(
                    Encoding.UTF8.GetBytes(refreshToken)));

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