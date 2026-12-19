using System.Net.Mail;

namespace HealthTracker.Api.Services;

/// <summary>Sends plain-text email through the SMTP settings already used for password resets.</summary>
public interface IEmailSender
{
    /// <summary>Whether SMTP is configured.</summary>
    bool IsConfigured { get; }

    /// <summary>Sends a message; returns false (and logs) when it couldn't be sent.</summary>
    /// <param name="to">Recipient.</param>
    /// <param name="subject">Subject line.</param>
    /// <param name="body">Plain-text body.</param>
    /// <param name="replyTo">Optional Reply-To address (e.g. the user who wrote to support).</param>
    /// <param name="ct">Cancellation token.</param>
    Task<bool> SendAsync(string to, string subject, string body, string? replyTo = null, CancellationToken ct = default);
}

/// <summary>SMTP implementation (<c>Smtp:Host</c>, <c>Smtp:Port</c>, <c>Smtp:Username</c>, <c>Smtp:Password</c>, <c>Smtp:From</c>).</summary>
public sealed class SmtpEmailSender(IConfiguration config, ILogger<SmtpEmailSender> log) : IEmailSender
{
    /// <inheritdoc />
    public bool IsConfigured => !string.IsNullOrWhiteSpace(config["Smtp:Host"]);

    /// <inheritdoc />
    public async Task<bool> SendAsync(string to, string subject, string body, string? replyTo = null, CancellationToken ct = default)
    {
        if (!IsConfigured || string.IsNullOrWhiteSpace(to) || SetupCodes.IsPlaceholderEmail(to))
            return false;
        try
        {
            using var client = new SmtpClient(config["Smtp:Host"], int.TryParse(config["Smtp:Port"], out var port) ? port : 587)
            {
                EnableSsl = true,
                Credentials = new System.Net.NetworkCredential(config["Smtp:Username"], config["Smtp:Password"])
            };
            using var msg = new MailMessage(config["Smtp:From"] ?? config["Smtp:Username"]!, to, subject, body);
            if (!string.IsNullOrWhiteSpace(replyTo) && MailAddress.TryCreate(replyTo, out var reply))
                msg.ReplyToList.Add(reply);
            await client.SendMailAsync(msg, ct);
            return true;
        }
        catch (Exception ex) when (ex is SmtpException or InvalidOperationException or FormatException)
        {
            log.LogError(ex, "Email to {Domain} could not be sent", to.Split('@').LastOrDefault());
            return false;
        }
    }
}
