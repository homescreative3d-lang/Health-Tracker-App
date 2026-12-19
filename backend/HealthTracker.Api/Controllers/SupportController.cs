using System.Text.Json;
using HealthTracker.Api.Contracts;
using HealthTracker.Api.Data;
using HealthTracker.Api.Models;
using HealthTracker.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace HealthTracker.Api.Controllers;

/// <summary>
/// Help and support: the written help guide, the help assistant, and "Email support", which
/// emails the support inbox with the user's email as Reply-To so the team can answer directly.
/// </summary>
[Route("api/support")]
[EnableRateLimiting("support")]
public class SupportController(AppDbContext db, IHelpAssistant assistant, IEmailSender email, IConfiguration config, ILogger<SupportController> log) : ApiControllerBase
{
    /// <summary>The help guide sections.</summary>
    [AllowAnonymous]
    [HttpGet("guide")]
    [DisableRateLimiting]
    public IActionResult Guide() => Ok(HelpGuide.Sections.Select(s => new { title = s.Title, body = s.Body }));

    /// <summary>Asks the help assistant (answers only from the help guide).</summary>
    [AllowAnonymous]
    [HttpPost("ask")]
    [ProducesResponseType<HelpAnswerResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Ask(HelpAskRequest request, CancellationToken ct) => Ok(await assistant.AskAsync(request, ct));

    /// <summary>
    /// Sends a message to support. Signed-in users' account email is used as the reply address;
    /// visitors must give one. The message is stored even if email can't be sent.
    /// </summary>
    /// <response code="200">Sent (or stored for the team).</response>
    /// <response code="400">Missing message or reply email.</response>
    [AllowAnonymous]
    [HttpPost("email")]
    public async Task<IActionResult> EmailSupport(SupportEmailRequest r, CancellationToken ct)
    {
        var subject = (r.Subject ?? "").Trim();
        var message = (r.Message ?? "").Trim();
        if (message.Length < 10)
            return BadRequestMessage("Tell us a little more (at least 10 characters) so we can help.");
        if (message.Length > 5000)
            return BadRequestMessage("Keep the message under 5,000 characters.");
        AppUser? user = null;
        if (Guid.TryParse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var uid))
            user = await db.Users.FindAsync([uid], ct);
        var replyTo = user is not null && !SetupCodes.IsPlaceholderEmail(user.Email) ? user.Email : (r.Email ?? "").Trim().ToLowerInvariant();
        if (!System.Text.RegularExpressions.Regex.IsMatch(replyTo, @"^[^@\s]+@[^@\s]+\.[^@\s]{2,}$"))
            return BadRequestMessage("Enter your email so we can reply, for example name@example.com.");
        var name = user?.DisplayName ?? (r.Name ?? "").Trim();
        var context = new { page = r.Page, appVersion = r.AppVersion, mode = r.Mode, userId = user?.Id, phone = user?.Phone, userAgent = Request.Headers.UserAgent.ToString() };
        var ticket = new SupportTicket
        {
            UserId = user?.Id,
            Email = replyTo,
            Name = name,
            Subject = subject.Length == 0 ? "Help request" : subject[..Math.Min(subject.Length, 150)],
            Message = message,
            ContextJson = JsonSerializer.Serialize(context)
        };
        db.SupportTickets.Add(ticket);
        await db.SaveChangesAsync(ct);

        var inbox = config["Support:Email"] ?? config["Smtp:From"] ?? config["Smtp:Username"];
        var reference = ticket.Id.ToString("N")[..8].ToUpperInvariant();
        var sent = false;
        if (!string.IsNullOrWhiteSpace(inbox))
        {
            sent = await email.SendAsync(inbox, $"[Tended support {reference}] {ticket.Subject}",
                $"From: {name} <{replyTo}>\nReference: {reference}\nPage: {r.Page}\nMode: {r.Mode}\nApp version: {r.AppVersion}\nUser id: {user?.Id}\n\n{message}\n\n(Reply to this email to answer {name} directly.)",
                replyTo, ct);
            if (sent)
                await email.SendAsync(replyTo, $"We got your message ({reference})",
                    $"Hello {name},\n\nThanks for writing to Tended support. We've received your message and will reply to this address.\n\nReference: {reference}\n\nYour message:\n{message}\n\n— Tended support", null, ct);
        }
        ticket.Status = sent ? "emailed" : email.IsConfigured ? "email_failed" : "stored";
        await db.SaveChangesAsync(ct);
        if (!sent)
            log.LogWarning("Support ticket {Reference} stored but not emailed ({Status})", reference, ticket.Status);
        return Ok(new
        {
            reference,
            status = ticket.Status,
            message = sent
                ? $"Sent. We'll reply to {replyTo}. Your reference is {reference}."
                : $"We've saved your message (reference {reference}) and will reply to {replyTo}."
        });
    }
}
