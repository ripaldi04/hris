using HRIS.Notification.Api.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HRIS.Notification.Api.Controllers;

public record NotificationResponse(
    Guid Id,
    string EventType,
    string Recipient,
    string Subject,
    string Status,
    int Attempts,
    string? Error,
    DateTime CreatedAt,
    DateTime? SentAt);

/// <summary>Riwayat email yang dikirim service ini.</summary>
[ApiController]
[Route("notifications")]
[Authorize(Roles = "Admin,HR")]
public class NotificationsController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public Task<List<NotificationResponse>> List([FromQuery] int take = 50, CancellationToken ct = default) =>
        db.Logs.AsNoTracking()
            .OrderByDescending(l => l.CreatedAt)
            .Take(Math.Clamp(take, 1, 200))
            .Select(l => new NotificationResponse(l.Id, l.EventType, l.Recipient, l.Subject, l.Status.ToString(),
                l.Attempts, l.Error, l.CreatedAt, l.SentAt))
            .ToListAsync(ct);
}
