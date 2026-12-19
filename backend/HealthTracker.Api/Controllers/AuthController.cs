using HealthTracker.Api.Contracts;
using HealthTracker.Api.Data;
using HealthTracker.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HealthTracker.Api.Controllers;

/// <summary>
/// Account registration, sign-in and the current-user lookup.
/// </summary>
[Route("api/auth")]
[Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("auth")]
public class AuthController(IAuthService auth, AppDbContext db) : ApiControllerBase
{
    /// <summary>
    /// Creates an account and signs the user in.
    /// </summary>
    /// <remarks>An empty patient record is created for the user; the app's onboarding fills it in.</remarks>
    /// <param name="request">Email, password (min 8 characters) and display name (min 2 characters).</param>
    /// <response code="200">Account created; returns the user and a JWT valid for 8 hours.</response>
    /// <response code="409">The email is already registered, or the input is invalid.</response>
    [HttpPost("register")]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AuthResponse>> Register(RegisterRequest request)
    {
        try
        {
            return Ok(await auth.Register(request));
        }
        catch (InvalidOperationException e)
        {
            return Conflict(new { message = e.Message });
        }
    }

    /// <summary>
    /// Signs in with email and password.
    /// </summary>
    /// <param name="request">Credentials.</param>
    /// <response code="200">Returns the user and a JWT valid for 8 hours.</response>
    /// <response code="401">Email or password is wrong.</response>
    [HttpPost("login")]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<AuthResponse>> Login(LoginRequest request)
    {
        try
        {
            return Ok(await auth.Login(request));
        }
        catch (SetupRequiredException e)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = e.Message, code = "setup_required" });
        }
        catch (UnauthorizedAccessException e)
        {
            return Unauthorized(new { message = e.Message, code = "invalid_login" });
        }
    }

    /// <summary>
    /// First sign-in of an account an organisation created: email or mobile number, the one-time
    /// setup code, and the new password. Signs the user in.
    /// </summary>
    /// <param name="request">Identifier, setup code and new password.</param>
    /// <response code="200">Signed in.</response>
    /// <response code="400">Password too short.</response>
    /// <response code="401">Unknown account, wrong or expired code.</response>
    [HttpPost("first-login")]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<AuthResponse>> FirstLogin(FirstLoginRequest request)
    {
        try
        {
            return Ok(await auth.FirstLogin(request));
        }
        catch (InvalidOperationException e)
        {
            return BadRequestMessage(e.Message);
        }
        catch (UnauthorizedAccessException e)
        {
            return Unauthorized(new { message = e.Message, code = "invalid_setup_code" });
        }
    }

    /// <summary>
    /// Returns the signed-in user.
    /// </summary>
    /// <response code="200">The current user (short-lived photo URL, phone, and patient-portal status: <c>isLinkedPatient</c>, <c>linkedPatientIds</c>, <c>canMarkOwnDoses</c>).</response>
    /// <response code="401">The token is missing, expired, or the account no longer exists.</response>
    [Authorize]
    [Microsoft.AspNetCore.RateLimiting.DisableRateLimiting]
    [HttpGet("me")]
    [ProducesResponseType<UserResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<UserResponse>> Me()
    {
        var user = await db.Users.SingleOrDefaultAsync(x => x.Id == CurrentUserId);
        if (user is null || user.IsDeleted)
            return Unauthorized();
        return Ok(await auth.ToResponse(user));
    }
}
