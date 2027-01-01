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
public class AuthController(IAuthService auth, IEmailCodes codes, IGoogleTokenVerifier google, AppDbContext db) : ApiControllerBase
{
    /// <summary>
    /// Which ways of signing in are set up (public).
    /// </summary>
    /// <response code="200"><c>googleClientId</c> is null when Google sign-in isn't set up.</response>
    [HttpGet("options")]
    public ActionResult<SignInOptionsResponse> Options() => Ok(new SignInOptionsResponse(google.ClientId));

    /// <summary>
    /// Starts a new account and emails a 6-digit code. Finish with <c>confirm-email</c>.
    /// </summary>
    /// <param name="request">Email, password (min 8 characters), display name (min 2 characters), and <c>confirmEmail: true</c>.</param>
    /// <response code="202">Code sent. Nothing is created until it is entered.</response>
    /// <response code="409">The email is already registered, or the input is invalid.</response>
    /// <response code="503">Email isn't working.</response>
    [HttpPost("register")]
    [ProducesResponseType<EmailCodeSentResponse>(StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Register(RegisterRequest request) => Run(async () => new SignInOutcome(null, await auth.Register(request)));

    /// <summary>
    /// Checks the emailed code and signs in.
    /// </summary>
    /// <remarks>A new account gets an empty patient record; the app's onboarding fills it in.</remarks>
    /// <param name="request">The id from the earlier response and the code.</param>
    /// <response code="200">Returns the user and a JWT valid for 8 hours.</response>
    /// <response code="400">Wrong, expired or used code.</response>
    [HttpPost("confirm-email")]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public Task<IActionResult> ConfirmEmail(ConfirmEmailRequest request) => Run(async () => new SignInOutcome(await auth.ConfirmEmail(request), null));

    /// <summary>
    /// Emails a new code; the previous one stops working.
    /// </summary>
    /// <param name="request">The id from the earlier response.</param>
    /// <response code="202">Code sent.</response>
    /// <response code="429">Asked again within a minute.</response>
    [HttpPost("resend-code")]
    [ProducesResponseType<EmailCodeSentResponse>(StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public Task<IActionResult> ResendCode(ResendCodeRequest request) => Run(async () => new SignInOutcome(null, await codes.ResendAsync(request.ConfirmationId)));

    /// <summary>
    /// Signs in with email (or mobile number) and password.
    /// </summary>
    /// <param name="request">Credentials.</param>
    /// <response code="200">Returns the user and a JWT valid for 8 hours.</response>
    /// <response code="202">The email has to be confirmed first; a code was sent.</response>
    /// <response code="401">Email or password is wrong.</response>
    [HttpPost("login")]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<EmailCodeSentResponse>(StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public Task<IActionResult> Login(LoginRequest request) => Run(() => auth.Login(request));

    /// <summary>
    /// Signs in with Google.
    /// </summary>
    /// <param name="request">Google's ID token; <c>createAccount</c> to sign up.</param>
    /// <response code="200">Returns the user and a JWT valid for 8 hours.</response>
    /// <response code="202">Google doesn't run this mailbox, so a code was emailed to it.</response>
    /// <response code="401">The token isn't valid, or the password is wrong.</response>
    /// <response code="404"><c>google_no_account</c>: ask whether to create one, then send <c>createAccount</c>.</response>
    /// <response code="409"><c>google_password_needed</c>: send the account's password once to connect it.</response>
    [HttpPost("google")]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<EmailCodeSentResponse>(StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Google(GoogleSignInRequest request) => Run(() => auth.Google(request));

    /// <summary>Runs a sign-in step and turns its result or error into a response.</summary>
    async Task<IActionResult> Run(Func<Task<SignInOutcome>> step)
    {
        try
        {
            var outcome = await step();
            return outcome.Session is not null ? Ok(outcome.Session) : Accepted(outcome.CodeSent);
        }
        catch (SignInException e)
        {
            return StatusCode(e.Status, new { message = e.Message, code = e.Code });
        }
        catch (SetupRequiredException e)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = e.Message, code = "setup_required" });
        }
        catch (UnauthorizedAccessException e)
        {
            return Unauthorized(new { message = e.Message, code = "invalid_login" });
        }
        catch (DbUpdateException e) when (e.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation })
        {
            // Two sign-ups for one email can finish together: the unique index lets one through.
            return Conflict(new { message = "An account with this email already exists.", code = "conflict" });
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

    /// <summary>Swaps a session that still works for a new one, so a phone in use stays signed in.</summary>
    /// <response code="200">A new token.</response>
    /// <response code="401">The session has ended.</response>
    [Authorize]
    [HttpPost("renew")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Renew([FromServices] ITokenService tokens)
    {
        var user = await db.Users.SingleOrDefaultAsync(x => x.Id == CurrentUserId && !x.IsDeleted);
        return user is null ? Unauthorized() : Ok(new { token = tokens.Create(user) });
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
