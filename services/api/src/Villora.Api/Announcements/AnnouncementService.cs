using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Villora.Api.Administration;
using Villora.Api.Community;
using Villora.Api.Hosting;
using Villora.Api.Persistence;
using Villora.Modules.Announcements;
using Villora.Modules.Identity.Application;
using static Villora.Api.Identity.AuthEndpoints;
namespace Villora.Api.Announcements;

internal sealed class AnnouncementService(VilloraDbContext db, TimeProvider clock, PageCursors cursors, VillageStaffScope scope, StaffAccess staff, ISecurityEventRecorder audit)
{
    private const string Source = "resident-submission";
    private DbSet<Announcement> Notices => db.Set<Announcement>();
    private IQueryable<Announcement> Pending(Guid village) => Notices.Where(x => x.VillageId == village && (x.Status == "submitted" || x.Status == "approved"));
    private IQueryable<Announcement> Locked(Guid village, Guid id) => Notices.FromSqlInterpolated($"""SELECT * FROM announcements.submissions WHERE "Id"={id} AND "VillageId"={village} FOR UPDATE""");
    private static IResult Receipt(Announcement x) => Results.Ok(new NoticeReceipt(x.Id, x.Status, x.Version));
    private static NoticeFields? Normalize(NoticeFields? f)
    {
        if (f?.Language is not ("en" or "te") || TextParticipation.Plain(f.Title, 160) is not { } title || TextParticipation.Plain(f.Body, 2000) is not { } body
            || f.ExpiresAt <= f.EffectiveAt)
        {
            return null;
        }
        // PostgreSQL timestamps have microsecond precision. Validate the actual stored window.
        static DateTimeOffset? Stored(DateTimeOffset? value) => value is { } at ? new DateTimeOffset(at.UtcTicks - at.UtcTicks % 10, TimeSpan.Zero) : null;
        var start = Stored(f.EffectiveAt);
        var end = Stored(f.ExpiresAt);
        return end <= start ? null : new(f.Language, title, body, start, end);
    }
    internal async Task<IResult> Create(Guid village, Guid actor, CreateNotice input, CancellationToken ct)
    {
        if (input.RequestId == Guid.Empty || Normalize(input.Fields) is not { } f)
        {
            return Problem(400, "invalid_announcement");
        }
        var digest = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(f)));
        var existing = await Notices.SingleOrDefaultAsync(x => x.AuthorId == actor && x.RequestId == input.RequestId, ct);
        if (existing != null)
        {
            return existing.VillageId == village && existing.OriginalDigest == digest ? Receipt(existing) : Problem(409, "request_conflict");
        }
        var now = clock.GetUtcNow();
        if (f.ExpiresAt <= now)
        {
            return Problem(400, "invalid_window");
        }
        var notice = new Announcement
        {
            Id = Guid.CreateVersion7(),
            VillageId = village,
            AuthorId = actor,
            RequestId = input.RequestId,
            OriginalDigest = digest,
            Language = f.Language,
            Title = f.Title,
            Body = f.Body,
            EffectiveAt = f.EffectiveAt,
            ExpiresAt = f.ExpiresAt,
            CreatedAt = now
        };
        db.Add(notice);
        return Receipt(notice);
    }
    internal async Task<IResult> ChangeOwn(Guid village, Guid actor, Guid id, string action, int version, NoticeFields? fields, CancellationToken ct)
    {
        var row = await Locked(village, id).SingleOrDefaultAsync(x => x.AuthorId == actor, ct);
        if (row == null)
        {
            return Problem(404, "not_found");
        }
        if (row.Version != version)
        {
            return Problem(409, "stale_version");
        }
        switch (action)
        {
            case "edit" when row.Status is "draft" or "rejected":
                if (Normalize(fields) is not { } f || f.ExpiresAt <= clock.GetUtcNow())
                {
                    return Problem(400, "invalid_announcement");
                }
                (row.Language, row.Title, row.Body, row.EffectiveAt, row.ExpiresAt) = f;
                row.Status = "draft";
                row.RejectionReason = null;
                break;
            case "submit" when row.Status == "draft" && !(row.ExpiresAt <= clock.GetUtcNow()):
                row.Status = "submitted";
                break;
            case "cancel" when row.Status is "draft" or "rejected" or "submitted" or "approved":
                row.Status = "cancelled";
                break;
            default:
                return Problem(409, "invalid_transition");
        }
        row.Version++;
        return Receipt(row);
    }
    internal async Task<IResult> Public(Guid village, Guid? noticeId, int? limit, string? cursor, HttpContext http, CancellationToken ct)
    {
        http.Response.Headers.CacheControl = "no-store";
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        if (!await scope.Published.ContainsAsync(village, ct))
        {
            return Problem(404, "not_found");
        }
        var page = new TextPage(cursors, $"released:{village:N}:{noticeId:N}", limit, cursor);
        if (!page.Valid)
        {
            return Problem(400, "invalid_page");
        }
        var now = clock.GetUtcNow();
        var query = from n in Notices
                    join r in db.Set<AnnouncementRelease>() on n.Id equals r.AnnouncementId
                    where n.VillageId == village && (!noticeId.HasValue || n.Id == noticeId) && n.Status == "published" && (n.EffectiveAt == null || n.EffectiveAt <= now) && (n.ExpiresAt == null || n.ExpiresAt > now)
                    select new { n, r.PublishedAt };
        if (page.Id is Guid id)
        {
            query = query.Where(x => x.PublishedAt < page.Time || x.PublishedAt == page.Time && x.n.Id.CompareTo(id) < 0);
        }
        var rows = await query.OrderByDescending(x => x.PublishedAt).ThenByDescending(x => x.n.Id).Take(page.Limit + 1)
            .Select(x => new ReleasedItem(x.n.Id, x.n.Status, Source, new(x.n.Language, x.n.Title, x.n.Body, x.n.EffectiveAt, x.n.ExpiresAt), x.PublishedAt)).ToListAsync(ct);
        return page.Result(rows, x => x.PublishedAt, x => x.Id);
    }
    internal async Task<IResult> Page(Guid village, Guid actor, bool queue, int? limit, string? cursor, CancellationToken ct)
    {
        var page = new TextPage(cursors, $"submissions:{queue}:{actor:N}:{village:N}", limit, cursor);
        if (!page.Valid)
        {
            return Problem(400, "invalid_page");
        }
        var query = queue ? Pending(village) : Notices.Where(x => x.VillageId == village && x.AuthorId == actor);
        if (page.Id is Guid id)
        {
            query = query.Where(x => x.CreatedAt < page.Time || x.CreatedAt == page.Time && x.Id.CompareTo(id) < 0);
        }
        var rows = await query.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).Take(page.Limit + 1)
            .Select(x => new SubmissionItem(x.Id, x.Status, x.Version, Source, new(x.Language, x.Title, x.Body, x.EffectiveAt, x.ExpiresAt), x.RejectionReason, x.CreatedAt)).ToListAsync(ct);
        return page.Result(rows, x => x.CreatedAt, x => x.Id);
    }
    internal async Task<IResult> Queue(Guid village, int? limit, string? cursor, bool count, HttpContext http, CancellationToken ct)
    {
        http.Response.Headers.CacheControl = "no-store";
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var actor = await staff.CurrentVillageAsync(http.Request.Cookies[StaffEndpoints.Cookie], false, ct);
        if (actor == null)
        {
            return Problem(401, "invalid_session");
        }
        if (!await scope.Assigned(actor.UserId).Intersect(scope.Published).ContainsAsync(village, ct))
        {
            return Problem(404, "not_found");
        }
        return count ? Results.Ok(new QueueCount(await Pending(village).CountAsync(ct))) : await Page(village, actor.UserId, true, limit, cursor, ct);
    }
    internal async Task<IResult> Decide(Guid village, Guid id, string action, NoticeDecision input, HttpContext http, CancellationToken ct)
    {
        http.Response.Headers.CacheControl = "no-store";
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var token = http.Request.Cookies[StaffEndpoints.Cookie];
        var actor = await staff.CurrentVillageAsync(token, true, ct);
        if (actor == null)
        {
            return Problem(401, "invalid_session");
        }
        if (!await scope.PinAsync(actor.UserId, village, ct) || !await scope.Published.ContainsAsync(village, ct))
        {
            return Problem(404, "not_found");
        }
        // Drafts, including other residents' private drafts, are outside the staff decision surface.
        var row = await Locked(village, id).SingleOrDefaultAsync(x => x.Status == "submitted" || x.Status == "approved" || x.Status == "published", ct);
        if (row == null)
        {
            return Problem(404, "not_found");
        }
        var now = clock.GetUtcNow();
        if (!StaffAccess.IsCurrent(actor, token, now) || actor.AuthenticatedAt is not { } at || at > now || now - at > TimeSpan.FromMinutes(5))
        {
            return Problem(403, "recent_auth_required");
        }
        if (row.AuthorId == actor.UserId)
        {
            return Problem(403, "independent_review_required");
        }
        if (!StaffCommand.IsIdentifier(input.Reason) || action == "reject" && input.Reason is not ("inaccurate" or "unclear" or "out-of-scope" or "private-information"))
        {
            return Problem(400, "invalid_reason");
        }
        if (row.Version != input.ExpectedVersion)
        {
            return Problem(409, "stale_version");
        }
        switch (action, row.Status)
        {
            case ("approve", "submitted"): row.Status = "approved"; break;
            case ("reject", "submitted"): row.Status = "rejected"; row.RejectionReason = input.Reason; break;
            case ("publish", "approved") when !(row.ExpiresAt <= now):
                row.Status = "published";
                db.Add(new AnnouncementRelease { AnnouncementId = id, PublishedAt = now, PublisherId = actor.UserId });
                break;
            case ("archive", "published"): row.Status = "archived"; break;
            default: return Problem(409, "invalid_transition");
        }
        row.Version++;
        audit.Record(db, new("announcement." + action, "village-staff", actor.UserId.ToString("N"), "announcement", $"{village:N}/{id:N}", input.Reason, CorrelationId.Get(http)));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Receipt(row);
    }
}
