using System.Text.Json;
using HRIS.BuildingBlocks.Messaging;
using HRIS.Notification.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace HRIS.Notification.Api.Services;

public enum HandleOutcome
{
    Sent,
    /// <summary>Pesan ini sudah pernah diproses; tidak dikirim lagi.</summary>
    Duplicate,
    /// <summary>Jenis event tidak dikenal atau isinya tidak valid; tidak perlu dicoba lagi.</summary>
    Ignored,
    /// <summary>Pengiriman gagal; boleh dicoba lagi.</summary>
    Failed,
}

public record HandleResult(HandleOutcome Outcome, int Attempts = 0);

/// <summary>Mengubah satu event menjadi email dan mencatatnya.</summary>
public class NotificationHandler(
    AppDbContext db,
    IEmailSender sender,
    EmailTemplates templates,
    TimeProvider clock,
    ILogger<NotificationHandler> logger)
{
    public async Task<HandleResult> HandleAsync(string messageId, string eventType, string json, CancellationToken ct = default)
    {
        var log = await db.Logs.SingleOrDefaultAsync(l => l.MessageId == messageId, ct);
        if (log?.Status == NotificationStatus.Sent) return new HandleResult(HandleOutcome.Duplicate, log.Attempts);

        EmailMessage? email;
        try
        {
            email = eventType switch
            {
                EventNames.PayslipIssued => Render(json, (PayslipIssued e) => templates.PayslipIssued(e)),
                EventNames.LeaveReviewed => Render(json, (LeaveReviewed e) => templates.LeaveReviewed(e)),
                EventNames.UserInvited => Render(json, (UserInvited e) => templates.UserInvited(e)),
                EventNames.PasswordResetRequested => Render(json, (PasswordResetRequested e) => templates.PasswordResetRequested(e)),
                _ => null,
            };
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or NullReferenceException)
        {
            logger.LogWarning(ex, "Isi event {Type} {MessageId} tidak valid", eventType, messageId);
            email = null;
        }

        if (email is null || string.IsNullOrWhiteSpace(email.To))
        {
            logger.LogWarning("Event {Type} {MessageId} diabaikan", eventType, messageId);
            return new HandleResult(HandleOutcome.Ignored);
        }

        if (log is null)
        {
            log = new NotificationLog { MessageId = messageId, CreatedAt = clock.GetUtcNow().UtcDateTime };
            db.Logs.Add(log);
        }
        log.EventType = eventType;
        log.Recipient = email.To;
        log.Subject = email.Subject;
        log.Attempts++;

        try
        {
            await sender.SendAsync(email, ct);
            log.Status = NotificationStatus.Sent;
            log.SentAt = clock.GetUtcNow().UtcDateTime;
            log.Error = null;
            logger.LogInformation("Email \"{Subject}\" dikirim ke {To}", email.Subject, email.To);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.Status = NotificationStatus.Failed;
            log.Error = ex.Message.Length > 1000 ? ex.Message[..1000] : ex.Message;
            logger.LogWarning("Email ke {To} gagal (percobaan {Attempts}): {Error}", email.To, log.Attempts, ex.Message);
        }

        await db.SaveChangesAsync(ct);
        return new HandleResult(log.Status == NotificationStatus.Sent ? HandleOutcome.Sent : HandleOutcome.Failed, log.Attempts);
    }

    private static EmailMessage? Render<T>(string json, Func<T, EmailMessage> render) where T : class =>
        JsonSerializer.Deserialize<T>(json, OutboxExtensions.Json) is { } e ? render(e) : null;
}
