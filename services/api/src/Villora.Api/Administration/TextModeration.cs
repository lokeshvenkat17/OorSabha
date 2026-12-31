using System.Data;
using Microsoft.EntityFrameworkCore;
using Villora.Api.Community;
using Villora.Api.Hosting;
using Villora.Api.Persistence;
using Villora.Modules.Community.Application;
using Villora.Modules.Community.Domain;
using Villora.Modules.Identity.Application;
using Villora.Modules.Moderation;
using static Villora.Api.Identity.AuthEndpoints;
namespace Villora.Api.Administration;

internal static class TextModeration
{
    internal static void MapTextModeration(this RouteGroupBuilder admin)
    {
        var group = admin.MapGroup("/workspace/villages/{villageId:guid}/reports").ProducesProblem(401).ProducesProblem(404);
        group.MapGet("", ListAsync).WithName("ListOpenVillageReports").WithSummary("Village Admin only. Open reports newest first. No reporter or author identity.")
            .Produces<PagedResult<ReportItem>>().ProducesProblem(400);
        group.MapPost("/{reportId:guid}/resolution", ResolveAsync).WithName("ResolveVillageReport")
            .WithSummary("Resolve one report: dismiss or remove. Requires recent staff MFA, staff Origin/CSRF headers and an audit reason identifier.")
            .Produces(204).ProducesProblem(400).ProducesProblem(403).ProducesProblem(409).ProducesProblem(415);
    }
    private static async Task<IResult> ListAsync(Guid villageId, int? limit, string? cursor, HttpContext http, VilloraDbContext db, StaffAccess staff,
        VillageStaffScope scope, PageCursors cursors, CancellationToken ct)
    {
        http.Response.Headers.CacheControl = "no-store";
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var actor = await staff.CurrentVillageAsync(http.Request.Cookies[StaffEndpoints.Cookie], false, ct);
        if (actor is null)
        {
            return Problem(401, "invalid_session");
        }
        if (!await scope.Assigned(actor.UserId).Intersect(scope.Published).ContainsAsync(villageId, ct))
        {
            return Problem(404, "not_found");
        }
        var page = new TextPage(cursors, $"reports:{actor.UserId:N}:{villageId:N}", limit, cursor);
        if (!page.Valid)
        {
            return Problem(400, "invalid_page");
        }
        var reports = db.Set<TextReport>().Where(x => x.VillageId == villageId && x.Decision == null);
        if (page.Id is Guid id)
        {
            reports = reports.Where(x => x.CreatedAt < page.Time || x.CreatedAt == page.Time && x.Id.CompareTo(id) < 0);
        }
        var entries = db.Set<CommunityText>();
        var rows = await (from r in reports
                          join t in entries on r.TargetId equals t.Id
                          orderby r.CreatedAt descending, r.Id descending
                          select new ReportItem(r.Id, t.Id, t.ParentId, t.Body, r.Category, r.CreatedAt,
                              t.HiddenAt != null || entries.Any(p => p.Id == t.ParentId && p.HiddenAt != null))).Take(page.Limit + 1).ToListAsync(ct);
        return page.Result(rows, x => x.CreatedAt, x => x.Id);
    }
    private static async Task<IResult> ResolveAsync(Guid villageId, Guid reportId, ResolveTextReport input, HttpContext http,
        VilloraDbContext db, StaffAccess staff, VillageStaffScope scope, TimeProvider clock, ISecurityEventRecorder audit, CancellationToken ct)
    {
        http.Response.Headers.CacheControl = "no-store";
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var token = http.Request.Cookies[StaffEndpoints.Cookie];
        var actor = await staff.CurrentVillageAsync(token, true, ct);
        if (actor is null)
        {
            return Problem(401, "invalid_session");
        }
        if (!await scope.PinAsync(actor.UserId, villageId, ct) || !await scope.Published.ContainsAsync(villageId, ct))
        {
            return Problem(404, "not_found");
        }
        if (input.Decision is not ("remove" or "dismiss") || !StaffCommand.IsIdentifier(input.Reason))
        {
            return Problem(400, "invalid_resolution");
        }
        var report = await db.Set<TextReport>().FromSqlInterpolated($"""SELECT * FROM moderation.text_reports WHERE "Id"={reportId} AND "VillageId"={villageId} FOR UPDATE""").SingleOrDefaultAsync(ct);
        if (report is null)
        {
            return Problem(404, "not_found");
        }
        var target = await TextEntries.ForUpdate(db, villageId, report.TargetId).SingleAsync(ct);
        var now = clock.GetUtcNow();
        if (!StaffAccess.IsCurrent(actor, token, now) || actor.AuthenticatedAt is not { } at || at > now || now - at > TimeSpan.FromMinutes(5))
        {
            return Problem(403, "recent_auth_required");
        }
        if (report.Decision is not null)
        {
            return report.Decision == input.Decision && report.Ticket == input.Reason ? Results.NoContent() : Problem(409, "already_resolved");
        }
        if (input.Decision == "remove")
        {
            TextEntries.RemoveAfterReview(target, now);
        }
        report.Decision = input.Decision;
        report.Ticket = input.Reason;
        audit.Record(db, new("moderation." + input.Decision, "village-staff", actor.UserId.ToString("N"), "community-report",
            $"{villageId:N}/{report.Id:N}/{target.Id:N}", input.Reason, CorrelationId.Get(http)));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Results.NoContent();
    }
}
