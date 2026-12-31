using System.Data;
using Microsoft.EntityFrameworkCore;
using Villora.Api.Administration;
using Villora.Api.Hosting;
using Villora.Api.Persistence;
using Villora.Modules.Directory;
using Villora.Modules.Identity.Application;
using static Villora.Api.Identity.AuthEndpoints;
namespace Villora.Api.DirectoryContacts;

internal static class ContactEndpoints
{
    internal static void MapContacts(this RouteGroupBuilder admin, RouteGroupBuilder v1)
    {
        var group = admin.MapGroup("/workspace/villages/{villageId:guid}/contacts").WithTags("Directory").WithDescription("Village staff cookie required. Writes require same-origin CSRF headers, MFA within five minutes, the current expectedVersion and a reason ticket identifier.");
        group.MapGet("", (Guid villageId, int? limit, string? cursor, ContactService service, HttpContext http, CancellationToken ct) =>
            service.List(villageId, true, limit ?? 20, cursor, http, ct)).Produces<PagedResult<StaffContact>>().ProducesProblem(401).ProducesProblem(404).ProducesProblem(400);
        v1.MapGet("/villages/{villageId:guid}/contacts", (Guid villageId, int? limit, string? cursor, ContactService service, HttpContext http, CancellationToken ct) =>
            service.List(villageId, false, limit ?? 20, cursor, http, ct)).WithTags("Directory").Produces<PagedResult<PublicContact>>().ProducesProblem(404).ProducesProblem(400)
            .ProducesProblem(429).RequireRateLimiting(RateLimitingSetup.GeographyBrowse);
        Write(group.MapPut("/{contactId:guid}/draft", (Guid villageId, Guid contactId, ContactDraft input, ContactService service, HttpContext http, CancellationToken ct) =>
            service.Change(villageId, contactId, "draft", input, new(input.ExpectedVersion, input.Reason), http, ct)))
            .WithDescription("Use a random contact UUID and expectedVersion 0 for creation; supply the current version for a correction. Office landlines only (+91-8577-2xxxxx). Publication basis: institution-published-office-landline. Categories: panchayat-office, school-office, health-centre-office, mandal-office. Cite the official HTTPS gov.in or nic.in source listing this line. Dates must be future instants within one year.");
        foreach (var action in new[] { "review", "publish", "withdraw" })
        {
            Write(group.MapPost("/{contactId:guid}/" + action, (Guid villageId, Guid contactId, ContactDecision input, ContactService service, HttpContext http, CancellationToken ct) =>
                service.Change(villageId, contactId, action, null, input, http, ct))).WithSummary(action + " the current institutional contact revision");
        }
    }
    private static RouteHandlerBuilder Write(RouteHandlerBuilder route) => route.Produces<StaffContact>().ProducesProblem(400).ProducesProblem(401)
        .ProducesProblem(403).ProducesProblem(404).ProducesProblem(409).ProducesProblem(415);
}

internal sealed class ContactService(VilloraDbContext db, StaffAccess staff, VillageStaffScope scope, PageCursors cursors, TimeProvider clock, ISecurityEventRecorder audit)
{
    private IQueryable<ContactRevision> Rows(Guid village) => db.Set<ContactRevision>().Where(r => r.VillageId == village);
    private static ContactFields Fields(ContactRevision r) => new(r.Category, r.Institution, r.OfficeLandline, r.SourceUrl, r.PublicationBasis, r.NextReviewAt, r.ExpiresAt);
    private static StaffContact StaffView(ContactRevision r) => new(r.ContactId, r.Revision, r.Version, r.State, Fields(r), r.ReviewedAt);

    internal async Task<IResult> List(Guid village, bool workspace, int limit, string? cursor, HttpContext http, CancellationToken ct)
    {
        http.Response.Headers.CacheControl = "no-store";
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var allowed = scope.Published;
        var binding = $"directory:{village:N}:{workspace}";
        if (workspace)
        {
            var actor = await staff.CurrentVillageAsync(http.Request.Cookies[StaffEndpoints.Cookie], false, ct);
            if (actor is null)
            {
                return Results.Unauthorized();
            }
            allowed = scope.Assigned(actor.UserId);
            binding += actor.UserId.ToString("N");
        }
        if (!await allowed.ContainsAsync(village, ct))
        {
            return Results.NotFound();
        }
        var pos = cursor == null ? null : cursors.TryRead(cursor, binding);
        if (limit is < 1 or > 50 || (cursor != null && pos == null))
        {
            return Problem(400, "invalid_page");
        }
        var rows = Rows(village).AsNoTracking();
        var now = clock.GetUtcNow();
        var query = workspace ? rows.Where(r => !rows.Any(other => other.ContactId == r.ContactId && other.Revision > r.Revision))
            : rows.Where(r => r.State == "published" && r.ReviewedAt != null && r.NextReviewAt > now && r.ExpiresAt > now);
        if (pos != null)
        {
            query = query.Where(r => r.ContactId.CompareTo(pos.Id) > 0);
        }
        var result = await query.OrderBy(r => r.ContactId).Take(limit + 1).ToListAsync(ct);
        var more = result.Count > limit;
        var page = new PageInfo(more, more ? cursors.Create(binding, new("", result[limit - 1].ContactId)) : null);
        return workspace ? Results.Ok(new PagedResult<StaffContact>(result.Take(limit).Select(StaffView).ToList(), page))
            : Results.Ok(new PagedResult<PublicContact>(result.Take(limit).Select(r => new PublicContact(r.ContactId, Fields(r), r.ReviewedAt!.Value)).ToList(), page));
    }

    internal async Task<IResult> Change(Guid village, Guid id, string action, ContactDraft? draft, ContactDecision input, HttpContext http, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var token = http.Request.Cookies[StaffEndpoints.Cookie];
        var actor = await staff.CurrentVillageAsync(token, true, ct);
        if (actor == null)
        {
            return Results.Unauthorized();
        }
        if (!await scope.PinAsync(actor.UserId, village, ct))
        {
            return Results.NotFound();
        }
        // Covers first insertion as well as edits by different staff accounts. Re-read under READ COMMITTED after waiting.
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(861407, hashtext({id.ToString("N")}))", ct);
        var now = clock.GetUtcNow();
        if (!StaffAccess.IsCurrent(actor, token, now))
        {
            return Results.Unauthorized();
        }
        if (actor.AuthenticatedAt is not { } at || at > now || now - at > TimeSpan.FromMinutes(5))
        {
            return Problem(403, "recent_auth_required");
        }
        if (id == Guid.Empty || !StaffCommand.IsIdentifier(input.Reason) || draft != null && !draft.Valid(now))
        {
            return Problem(400, "invalid_contact");
        }
        var change = await InstitutionalContacts.ApplyAsync(db, village, id, actor.UserId, action, draft is null ? null : new(draft.Category,
            draft.Institution, draft.OfficeLandline, draft.SourceUrl, draft.PublicationBasis, draft.NextReviewAt, draft.ExpiresAt), input.ExpectedVersion, now, ct);
        if (change.Revision is not { } current)
        {
            return change.Error switch
            {
                "not_found" => Results.NotFound(),
                "independent_review_required" => Problem(403, change.Error),
                _ => Problem(409, change.Error!),
            };
        }
        audit.Record(db, new("directory." + action, "village-staff", actor.UserId.ToString("N"), "office-contact",
            FormattableString.Invariant($"{village:N}/{id:N}/{current.Version}"), input.Reason, CorrelationId.Get(http)));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Results.Ok(StaffView(current));
    }
}
