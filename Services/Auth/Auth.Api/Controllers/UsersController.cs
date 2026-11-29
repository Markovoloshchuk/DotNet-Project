using Auth.Api.Data;
using Auth.Api.Models.Requests;
using Auth.Api.Models.Responses;
using Auth.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Auth.Api.Controllers;

[ApiController]
[Route("users")]
[Authorize]
public sealed class UsersController : ControllerBase
{
    private const string AdminRole = "Admin";

    private readonly UserManager<ApplicationUser> _userManager;
    private readonly RoleManager<IdentityRole> _roleManager;
    private readonly AuthDbContext _dbContext;
    private readonly IJwtTokenService _jwtTokenService;
    private readonly TimeProvider _timeProvider;

    public UsersController(
        UserManager<ApplicationUser> userManager,
        RoleManager<IdentityRole> roleManager,
        AuthDbContext dbContext,
        IJwtTokenService jwtTokenService,
        TimeProvider timeProvider)
    {
        _userManager = userManager;
        _roleManager = roleManager;
        _dbContext = dbContext;
        _jwtTokenService = jwtTokenService;
        _timeProvider = timeProvider;
    }

    // GET /users
    // Admin only.
    [HttpGet]
    [Authorize(Roles = AdminRole)]
    public async Task<IActionResult> GetUsers()
    {
        var users = await _userManager.Users
            .AsNoTracking()
            .OrderBy(user => user.Email)
            .ToListAsync(HttpContext.RequestAborted);

        return Ok(users.Select(MapUser));
    }

    // GET /users/{id}
    // Owner or Admin.
    [HttpGet("{id}")]
    public async Task<IActionResult> GetUser(
        string id)
    {
        if (!CanManageUser(id))
        {
            return Forbid();
        }

        var user = await _userManager.FindByIdAsync(id);

        if (user is null)
        {
            return NotFound(new
            {
                message = "User was not found."
            });
        }

        return Ok(MapUser(user));
    }

    // PUT /users/{id}
    // Owner or Admin.
    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateUser(
        string id,
        [FromBody] UpdateUserRequest request)
    {
        if (!CanManageUser(id))
        {
            return Forbid();
        }

        if (request.UserName is null && request.Email is null)
        {
            return BadRequest(new
            {
                message = "At least one user field must be provided."
            });
        }

        var user = await _userManager.FindByIdAsync(id);

        if (user is null)
        {
            return NotFound(new
            {
                message = "User was not found."
            });
        }

        var newUserName = request.UserName?.Trim();
        var newEmail = request.Email?.Trim();

        if (request.UserName is not null &&
            string.IsNullOrWhiteSpace(newUserName))
        {
            return BadRequest(new
            {
                message = "Username cannot be empty."
            });
        }

        if (request.Email is not null &&
            string.IsNullOrWhiteSpace(newEmail))
        {
            return BadRequest(new
            {
                message = "Email cannot be empty."
            });
        }

        // Check username uniqueness before changing the account.
        if (newUserName is not null &&
            !string.Equals(
                newUserName,
                user.UserName,
                StringComparison.Ordinal))
        {
            var existingUser =
                await _userManager.FindByNameAsync(newUserName);

            if (existingUser is not null &&
                existingUser.Id != user.Id)
            {
                return Conflict(new
                {
                    message = "This username is already taken."
                });
            }
        }

        // Check email uniqueness before changing the account.
        if (newEmail is not null &&
            !string.Equals(
                newEmail,
                user.Email,
                StringComparison.OrdinalIgnoreCase))
        {
            var existingUser =
                await _userManager.FindByEmailAsync(newEmail);

            if (existingUser is not null &&
                existingUser.Id != user.Id)
            {
                return Conflict(new
                {
                    message = "An account with this email already exists."
                });
            }
        }

        var profileChanged = false;
        var emailChanged = false;

        // Update username.
        if (newUserName is not null &&
            !string.Equals(
                newUserName,
                user.UserName,
                StringComparison.Ordinal))
        {
            var usernameResult =
                await _userManager.SetUserNameAsync(
                    user,
                    newUserName);

            if (!usernameResult.Succeeded)
            {
                return IdentityValidationProblem(usernameResult);
            }

            profileChanged = true;
        }

        // Update email.
        if (newEmail is not null &&
            !string.Equals(
                newEmail,
                user.Email,
                StringComparison.OrdinalIgnoreCase))
        {
            var emailResult =
                await _userManager.SetEmailAsync(
                    user,
                    newEmail);

            if (!emailResult.Succeeded)
            {
                return IdentityValidationProblem(emailResult);
            }

            // A changed email address must be confirmed again.
            user.EmailConfirmed = false;

            var updateResult =
                await _userManager.UpdateAsync(user);

            if (!updateResult.Succeeded)
            {
                return IdentityValidationProblem(updateResult);
            }

            profileChanged = true;
            emailChanged = true;
        }

        if (profileChanged)
        {
            // Invalidate outstanding Identity tokens.
            var stampResult =
                await _userManager.UpdateSecurityStampAsync(user);

            if (!stampResult.Succeeded)
            {
                return IdentityValidationProblem(stampResult);
            }

            // Revoke refresh tokens so the account must sign in again.
            await _jwtTokenService.RevokeAllRefreshTokensAsync(
                user.Id,
                GetIpAddress(),
                HttpContext.RequestAborted);
        }

        return Ok(new
        {
            user = MapUser(user),
            emailConfirmationRequired = emailChanged,
            message = emailChanged
                ? "User updated. The new email address must be confirmed. Request a confirmation email using /auth/resend-verification."
                : "User updated successfully."
        });
    }

    // DELETE /users/{id}
    // Admin only.
    [HttpDelete("{id}")]
    [Authorize(Roles = AdminRole)]
    public async Task<IActionResult> DeleteUser(
        string id)
    {
        var user = await _userManager.FindByIdAsync(id);

        if (user is null)
        {
            return NotFound(new
            {
                message = "User was not found."
            });
        }

        // Prevent an administrator from deleting their own account.
        if (string.Equals(
                GetCurrentUserId(),
                user.Id,
                StringComparison.Ordinal))
        {
            return Conflict(new
            {
                message = "You cannot delete your own account while signed in."
            });
        }

        // Do not allow deletion of the last administrator.
        if (await _userManager.IsInRoleAsync(user, AdminRole))
        {
            var administrators =
                await _userManager.GetUsersInRoleAsync(AdminRole);

            if (administrators.Count <= 1)
            {
                return Conflict(new
                {
                    message = "The last administrator cannot be deleted."
                });
            }
        }

        // Refresh tokens and role links are removed through cascade deletion.
        var result = await _userManager.DeleteAsync(user);

        if (!result.Succeeded)
        {
            return IdentityValidationProblem(result);
        }

        return NoContent();
    }

    // GET /users/{id}/refresh-tokens
    // Owner or Admin.
    [HttpGet("{id}/refresh-tokens")]
    public async Task<IActionResult> GetRefreshTokens(
        string id)
    {
        if (!CanManageUser(id))
        {
            return Forbid();
        }

        var userExists =
            await _userManager.FindByIdAsync(id) is not null;

        if (!userExists)
        {
            return NotFound(new
            {
                message = "User was not found."
            });
        }

        var tokens = await _dbContext.RefreshTokens
            .AsNoTracking()
            .Where(token => token.UserId == id)
            .OrderByDescending(token => token.CreatedAtUtc)
            .ToListAsync(HttpContext.RequestAborted);

        var now = _timeProvider.GetUtcNow().UtcDateTime;

        var response = tokens.Select(token =>
            new RefreshTokenResponse(
                token.Id,
                token.CreatedAtUtc,
                token.ExpiresAtUtc,
                token.RevokedAtUtc,
                token.CreatedByIp,
                token.RevokedByIp,
                token.IsActive(now)));

        return Ok(response);
    }

    // GET /users/{id}/roles
    // Any authenticated user.
    [HttpGet("{id}/roles")]
    public async Task<IActionResult> GetUserRoles(
        string id)
    {
        var user = await _userManager.FindByIdAsync(id);

        if (user is null)
        {
            return NotFound(new
            {
                message = "User was not found."
            });
        }

        var roles = await _userManager.GetRolesAsync(user);

        return Ok(new UserRolesResponse(
            user.Id,
            roles));
    }

    // POST /users/{id}/roles
    // Admin only.
    [HttpPost("{id}/roles")]
    [Authorize(Roles = AdminRole)]
    public async Task<IActionResult> AssignRole(
        string id,
        [FromBody] AssignRoleRequest request)
    {
        var user = await _userManager.FindByIdAsync(id);

        if (user is null)
        {
            return NotFound(new
            {
                message = "User was not found."
            });
        }

        var roleName = request.Role.Trim();

        var role = await _roleManager.FindByNameAsync(roleName);

        if (role is null)
        {
            return NotFound(new
            {
                message = "Role does not exist."
            });
        }

        if (await _userManager.IsInRoleAsync(user, role.Name!))
        {
            return Conflict(new
            {
                message = "User already has this role."
            });
        }

        var result = await _userManager.AddToRoleAsync(
            user,
            role.Name!);

        if (!result.Succeeded)
        {
            return IdentityValidationProblem(result);
        }

        // Revoke refresh tokens so new sessions receive updated role claims.
        await _jwtTokenService.RevokeAllRefreshTokensAsync(
            user.Id,
            GetIpAddress(),
            HttpContext.RequestAborted);

        return NoContent();
    }

    // DELETE /users/{id}/roles/{role}
    // Admin only.
    [HttpDelete("{id}/roles/{role}")]
    [Authorize(Roles = AdminRole)]
    public async Task<IActionResult> RemoveRole(
        string id,
        string role)
    {
        var user = await _userManager.FindByIdAsync(id);

        if (user is null)
        {
            return NotFound(new
            {
                message = "User was not found."
            });
        }

        var roleEntity = await _roleManager.FindByNameAsync(role);

        if (roleEntity is null)
        {
            return NotFound(new
            {
                message = "Role does not exist."
            });
        }

        var roleName = roleEntity.Name!;

        if (!await _userManager.IsInRoleAsync(user, roleName))
        {
            return NotFound(new
            {
                message = "User does not have this role."
            });
        }

        // Do not allow removal of the last administrator role.
        if (string.Equals(
                roleName,
                AdminRole,
                StringComparison.OrdinalIgnoreCase))
        {
            var administrators =
                await _userManager.GetUsersInRoleAsync(AdminRole);

            if (administrators.Count <= 1)
            {
                return Conflict(new
                {
                    message = "The last administrator role cannot be removed."
                });
            }
        }

        var result = await _userManager.RemoveFromRoleAsync(
            user,
            roleName);

        if (!result.Succeeded)
        {
            return IdentityValidationProblem(result);
        }

        // Revoke refresh tokens so new sessions receive updated role claims.
        await _jwtTokenService.RevokeAllRefreshTokensAsync(
            user.Id,
            GetIpAddress(),
            HttpContext.RequestAborted);

        return NoContent();
    }

    private bool CanManageUser(string targetUserId)
    {
        return User.IsInRole(AdminRole) ||
               string.Equals(
                   GetCurrentUserId(),
                   targetUserId,
                   StringComparison.Ordinal);
    }

    private string? GetCurrentUserId()
    {
        return User.FindFirst("userId")?.Value ??
               User.FindFirst("sub")?.Value;
    }

    private string? GetIpAddress()
    {
        return HttpContext.Connection.RemoteIpAddress?.ToString();
    }

    private static UserResponse MapUser(
        ApplicationUser user)
    {
        return new UserResponse(
            user.Id,
            user.UserName,
            user.Email,
            user.EmailConfirmed,
            user.CreatedAt);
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