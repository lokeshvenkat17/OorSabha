using System.Data;
using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Villora.Api.Hosting;
using Villora.Api.Persistence;
using Villora.Modules.Audit.Domain;
using static Villora.Api.Identity.AuthEndpoints;
namespace Villora.Api.Administration;

internal static class AuditReadService
{
    internal static async Task<IResult> Read(Guid? village, int limit, string? cursor, HttpContext http, StaffAccess staff, VillageStaffScope scope, VilloraDbContext db, PageCursors cursors, CancellationToken ct)
    {
        http.Response.Headers.CacheControl = "no-store";
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var token = http.Request.Cookies[StaffEndpoints.Cookie];
        string binding;
        if (village is Guid id)
        {
            var actor = await staff.CurrentVillageAsync(token, false, ct);
            if (actor is null)
            {
                return Results.Unauthorized();
            }
            if (!await scope.Assigned(actor.UserId).ContainsAsync(id, ct))
            {
                return Results.NotFound();
            }
            binding = $"audit:village:{id:N}:{actor.UserId:N}";
        }
        else
        {
            if (await staff.CurrentPlatformAsync(token, ct) is not { } platform)
            {
                return Results.Unauthorized();
            }
            binding = $"audit:platform:{platform.Name}";
        }
        var position = cursor is null ? null : cursors.TryRead(cursor, binding);
        long ticks = 0;
        if (limit is < 1 or > 50 || cursor is not null && (position is null || !long.TryParse(position.Name, CultureInfo.InvariantCulture, out ticks)))
        {
            return Problem(400, "invalid_page");
        }
        var query = Allowed(db, village);
        if (position is not null)
        {
            var time = new DateTimeOffset(ticks, TimeSpan.Zero);
            query = query.Where(e => e.OccurredAt < time || e.OccurredAt == time && e.Id.CompareTo(position.Id) < 0);
        }
        var rows = await query.OrderByDescending(e => e.OccurredAt).ThenByDescending(e => e.Id).Take(limit + 1)
            .Select(e => new { e.Id, e.Action, e.OccurredAt }).ToListAsync(ct);
        var more = rows.Count > limit;
        var next = more ? cursors.Create(binding, new(rows[limit - 1].OccurredAt.UtcTicks.ToString(CultureInfo.InvariantCulture), rows[limit - 1].Id)) : null;
        return Results.Ok(new PagedResult<AuditEntry>(rows.Take(limit).Select(e => new AuditEntry(e.Action, e.OccurredAt)).ToList(), new(more, next)));
    }
    // Match the writer's complete target grammar. A credential target or arbitrary payload is never a village scope.
    private static IQueryable<SecurityEvent> Allowed(VilloraDbContext db, Guid? village)
    {
        var root = "^" + (village?.ToString("N") ?? "[0-9a-f]{32}") + "/";
        var description = root + "[1-9][0-9]*$";
        var contact = root + "[0-9a-f]{32}/[1-9][0-9]*$";
        var all = db.Set<SecurityEvent>();
        var villageEvents = all.Where(e => e.ActorKind == "village-staff" && e.TargetId != null &&
            (e.Action == "village-description.update" && e.TargetType == "village-description" && Regex.IsMatch(e.TargetId, description) ||
             (e.Action == "moderation.remove" || e.Action == "moderation.dismiss") && e.TargetType == "community-report" && Regex.IsMatch(e.TargetId, root + "[0-9a-f]{32}/[0-9a-f]{32}$") ||
             (e.Action == "announcement.approve" || e.Action == "announcement.reject" || e.Action == "announcement.publish" || e.Action == "announcement.archive") && e.TargetType == "announcement" && Regex.IsMatch(e.TargetId, root + "[0-9a-f]{32}$") ||
             (e.Action == "directory.draft" || e.Action == "directory.review" || e.Action == "directory.publish" || e.Action == "directory.withdraw") && e.TargetType == "office-contact" && Regex.IsMatch(e.TargetId, contact)));
        if (village.HasValue)
        {
            return villageEvents;
        }
        const string version = "^[0-9a-f]{32}/[1-9][0-9]*/";
        var governance = all.Where(e => e.ActorKind == "staff" && e.TargetId != null &&
            (e.TargetType == "community" && (e.Action == "community.draft" || e.Action == "community.active-public" || e.Action == "community.active-unpublished" || e.Action == "community.suspended") && Regex.IsMatch(e.TargetId, version + "(draft|active-public|active-unpublished|suspended)$") ||
             e.TargetType == "village-admin-change" &&
             (e.Action == "village-admin.grant" && Regex.IsMatch(e.TargetId, version + "/[0-9a-f]{32}$") ||
              e.Action == "village-admin.replace" && Regex.IsMatch(e.TargetId, version + "[0-9a-f]{32}/[0-9a-f]{32}$") ||
              e.Action == "village-admin.revoke" && Regex.IsMatch(e.TargetId, version + "[0-9a-f]{32}/$"))));
        return villageEvents.Concat(governance).Concat(all.Where(e => e.TargetType == "PlatformAdmin" &&
            (e.ActorKind == "operator" && (e.Action == "staff.bootstrap" || e.Action == "staff.recover" || e.Action == "staff.revoke" || e.Action == "staff.succeed") ||
             e.ActorKind == "approver" && e.Action == "staff.succession-approved")));
    }
}
