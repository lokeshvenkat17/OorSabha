using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Villora.Api.Community;
using Villora.Api.Hosting;
using Villora.Api.Persistence;
using Villora.Modules.Administration.Domain;
using Villora.Modules.Community.Domain;
using Villora.Modules.Geography.Reading;
using Villora.Modules.Identity.Application;
using Villora.Modules.Identity.Domain;
using static Villora.Api.Identity.AuthEndpoints;
namespace Villora.Api.Administration;

internal sealed class VillageAdminManagement(VilloraDbContext db, StaffAccess staff, TimeProvider clock, PublicationScope publication,
    ActiveVillageCodes active, PageCursors cursors, ISecurityEventRecorder audit)
{
    internal Task<bool> PublishedAsync(Guid village, CancellationToken ct) => GeographyReader.PublishedVillageIds(db, publication, active.Codes).ContainsAsync(village, ct);
    private IQueryable<User> Eligible(Guid village) => from u in db.Set<User>()
                                                       join r in db.Set<ResidentRelationship>() on u.Id equals r.UserId
                                                       where r.VillageId == village && r.RevokedAt == null && u.Status == UserStatus.Active
                                                           && db.Set<Enrollment>().Any(e => e.UserId == u.Id && e.RevokedAt == null)
                                                       select u;
    internal async Task<IResult> SearchAsync(Guid village, string q, CancellationToken ct)
    {
        q = q.Trim();
        if (q.Length is < 2 or > 64 || q.Any(char.IsControl))
        {
            return Problem(400, "invalid_query");
        }
        return TypedResults.Ok(await Eligible(village).Where(u => u.DisplayName.StartsWith(q) && !db.Set<VillageAdmin>().Any(a => a.VillageId == village && a.UserId == u.Id))
            .OrderBy(u => u.DisplayName).ThenBy(u => u.Id).Take(20).Select(u => new VillageAdminUser(u.Id, u.DisplayName)).ToListAsync(ct));
    }
    private IQueryable<VillageAdminChange> Changes(Guid village) => db.Set<VillageAdminChange>().Where(c => c.VillageId == village);
    private async Task<long> Version(Guid village, CancellationToken ct) => await Changes(village).MaxAsync(c => (long?)c.Version, ct) ?? 0;
    private static string Tag(Guid village, long version) => FormattableString.Invariant($"\"{village:N}:{version}\"");
    internal async Task<IResult> ActiveAsync(Guid village, string? cursor, int limit, HttpContext http, CancellationToken ct)
    {
        var tag = Tag(village, await Version(village, ct));
        var binding = "village-admins:" + tag;
        var pos = cursor is null ? null : cursors.TryRead(cursor, binding);
        if (limit is < 1 or > 50 || (cursor is not null && pos is null))
        {
            return Problem(400, "invalid_page");
        }
        var users = from a in db.Set<VillageAdmin>()
                    join u in db.Set<User>() on a.UserId equals u.Id
                    where a.VillageId == village
                    select u;
        if (pos is not null)
        {
            users = users.Where(u => u.Id.CompareTo(pos.Id) > 0);
        }
        var rows = await users.OrderBy(u => u.Id).Take(limit + 1).Select(u => new VillageAdminUser(u.Id, u.DisplayName)).ToListAsync(ct);
        http.Response.Headers.ETag = tag;
        return Page(rows, limit, binding, u => new("", u.UserId));
    }
    internal async Task<IResult> HistoryAsync(Guid village, string? cursor, int limit, CancellationToken ct)
    {
        var binding = "village-admin-history:" + village;
        long before = long.MaxValue;
        if (limit is < 1 or > 50 || (cursor is not null && !long.TryParse(cursors.TryRead(cursor, binding)?.Name,
            NumberStyles.None, CultureInfo.InvariantCulture, out before)))
        {
            return Problem(400, "invalid_page");
        }
        var rows = await Changes(village).Where(c => c.Version < before).OrderByDescending(c => c.Version).Take(limit + 1).ToListAsync(ct);
        return Page(rows.Select(View).ToList(), limit, binding, c => new(c.Version.ToString(CultureInfo.InvariantCulture), Guid.Empty));
    }
    private Microsoft.AspNetCore.Http.HttpResults.Ok<PagedResult<T>> Page<T>(List<T> rows, int limit, string binding, Func<T, Keyset> position)
    {
        var more = rows.Count > limit;
        if (more)
        {
            rows.RemoveAt(limit);
        }
        return TypedResults.Ok(new PagedResult<T>(rows, new(more, more ? cursors.Create(binding, position(rows[^1])) : null)));
    }
    private static AssignmentChange View(VillageAdminChange c) => new(c.Version, c.Added, c.Removed, c.Actor, c.At, c.Reason, c.CorrelationId);
    internal async Task<IResult> ChangeAsync(Guid village, ChangeRequest input, string? precondition, string? key, HttpContext http, CancellationToken ct)
    {
        if (precondition is null)
        {
            return Problem(428, "precondition_required");
        }
        if (!Guid.TryParseExact(key, "D", out var requestId) || requestId == Guid.Empty || input.Added == input.Removed
            || input.Added == Guid.Empty || input.Removed == Guid.Empty || input.Reason is not { Length: > 0 and <= 64 }
            || !char.IsAsciiLetterOrDigit(input.Reason[0]) || !input.Reason.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_'))
        {
            return Problem(400, "invalid_change");
        }
        // All assignment writers (including first grant) and staff session changes serialize on the platform slot.
        // Then pin the village path and incoming resident eligibility through commit. Removal works even after disablement.
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var actor = await staff.LockAsync(ct);
        var token = http.Request.Cookies[StaffEndpoints.Cookie];
        if (RequireRecent(actor, token) is { } authError)
        {
            return authError;
        }
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            SELECT v.id FROM geo.revenue_villages v JOIN geo.subdistricts m ON m.id=v.subdistrict_id
            JOIN geo.districts d ON d.id=m.district_id JOIN geo.states s ON s.id=d.state_id
            WHERE v.id={village} FOR SHARE OF s,d,m,v
            """, ct);
        if (!await PublishedAsync(village, ct))
        {
            return Results.NotFound();
        }
        if (input.Added is Guid incoming)
        {
            var eligible = await db.Database.SqlQuery<int>($"""
                SELECT 1 AS "Value" FROM identity.users u JOIN community.residents r ON r.user_id=u.id
                JOIN identity.enrollments e ON e.user_id=u.id WHERE u.id={incoming} AND r.village_id={village}
                AND u.status={UserStatus.Active} AND r.revoked_at IS NULL AND e.revoked_at IS NULL FOR SHARE OF u,r,e
                """).ToListAsync(ct);
            if (eligible.Count == 0)
            {
                return Results.NotFound();
            }
        }
        if (RequireRecent(actor, token) is { } expired)
        {
            return expired;
        }
        var staffName = actor!.Name;
        var previous = await db.Set<VillageAdminChange>().SingleOrDefaultAsync(c => c.Actor == staffName && c.RequestId == requestId, ct);
        if (previous is not null)
        {
            return previous.VillageId == village && previous.Added == input.Added && previous.Removed == input.Removed && previous.Reason == input.Reason
                && precondition == Tag(village, previous.Version - 1) ? TypedResults.Ok(View(previous)) : Problem(409, "idempotency_conflict");
        }
        var version = await Version(village, ct);
        if (precondition != Tag(village, version))
        {
            return Problem(412, "version_mismatch");
        }
        var admins = db.Set<VillageAdmin>().Where(a => a.VillageId == village);
        var outgoing = input.Removed.HasValue ? await admins.SingleOrDefaultAsync(a => a.UserId == input.Removed, ct) : null;
        if ((input.Removed.HasValue && outgoing is null) || (input.Added.HasValue && await admins.AnyAsync(a => a.UserId == input.Added, ct)))
        {
            return Problem(409, "invalid_transition");
        }
        if (outgoing is not null)
        {
            db.Remove(outgoing);
        }
        if (input.Added is Guid added)
        {
            db.Add(new VillageAdmin { VillageId = village, UserId = added });
        }
        // PostgreSQL timestamptz stores microseconds. Return exactly the persisted receipt on first use and replay.
        var now = clock.GetUtcNow();
        now = now.AddTicks(-(now.Ticks % 10));
        var change = new VillageAdminChange
        {
            VillageId = village,
            Version = version + 1,
            Actor = staffName,
            Added = input.Added,
            Removed = input.Removed,
            Reason = input.Reason,
            RequestId = requestId,
            At = now,
            CorrelationId = CorrelationId.Get(http)
        };
        db.Add(change);
        var action = input.Added is null ? "revoke" : input.Removed is null ? "grant" : "replace";
        audit.Record(db, new("village-admin." + action, "staff", staffName, "village-admin-change", FormattableString.Invariant($"{village:N}/{change.Version}/{input.Removed:N}/{input.Added:N}"), input.Reason, change.CorrelationId));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return TypedResults.Ok(View(change));
    }
    private IResult? RequireRecent(PlatformStaff? actor, string? token)
    {
        var now = clock.GetUtcNow();
        if (!StaffAccess.IsCurrent(actor, token, now))
        {
            return Results.Unauthorized();
        }
        return actor!.AuthenticatedAt is { } login && login <= now && now - login <= TimeSpan.FromMinutes(5)
            ? null : Problem(403, "recent_auth_required");
    }
}
