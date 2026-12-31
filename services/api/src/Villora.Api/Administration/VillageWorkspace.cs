using System.Data;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Villora.Api.Hosting;
using Villora.Api.Persistence;
using Villora.Modules.Community.Application;
using Villora.Modules.Geography.Domain;
using Villora.Modules.Identity.Application;
using static Villora.Api.Identity.AuthEndpoints;
namespace Villora.Api.Administration;

internal sealed record WorkspaceVillage(Guid VillageId, string NameEn, string? NameLocal);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record DescriptionUpdate(string Description, string Reason);
internal static class VillageWorkspace
{
    private static string Tag(DescriptionView view) => FormattableString.Invariant($"\"description:{view.VillageId:N}:{view.Version}\"");
    internal static void MapVillageWorkspace(this RouteGroupBuilder admin, RouteGroupBuilder v1)
    {
        var group = admin.MapGroup("/workspace/villages");
        group.MapGet("", ListAsync).WithSummary("List only currently manageable villages for this VillageAdmin cookie")
            .Produces<WorkspaceVillage[]>().ProducesProblem(401);
        group.MapGet("/{villageId:guid}/description", ReadAsync).WithSummary("Read scoped community description and ETag")
            .Produces<DescriptionView>().ProducesProblem(401).ProducesProblem(404);
        group.MapPut("/{villageId:guid}/description", UpdateAsync).WithDescription("Requires VillageAdmin cookie with MFA within five minutes, staff Origin and CSRF headers, and exact description If-Match. Plain public text only; reason is an audit ticket identifier.")
            .Produces<DescriptionView>().ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(412).ProducesProblem(415).ProducesProblem(428);
        v1.MapGet("/villages/{villageId:guid}/description", async (Guid villageId, VilloraDbContext db, VillageStaffScope scope, HttpContext http, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            return await VillageDescriptions.ReadAsync(db, scope.Published, villageId, ct) is { } view ? Results.Ok(view) : Results.NotFound();
        })
            .RequireRateLimiting(RateLimitingSetup.GeographyBrowse).WithTags("Community").WithSummary("Public community description for an active published village; empty at version zero")
            .Produces<DescriptionView>().ProducesProblem(404).ProducesProblem(429);
    }
    private static async Task<IResult> ListAsync(HttpContext http, VilloraDbContext db, StaffAccess staff, VillageStaffScope scope, CancellationToken ct)
    {
        await using var snapshot = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var actor = await staff.CurrentVillageAsync(http.Request.Cookies[StaffEndpoints.Cookie], false, ct);
        if (actor is null)
        {
            return Results.Unauthorized();
        }
        var assigned = scope.Assigned(actor.UserId);
        var rows = await db.Set<RevenueVillage>().Where(v => assigned.Contains(v.Id)).OrderBy(v => v.NameEn).ThenBy(v => v.Id)
            .Select(v => new WorkspaceVillage(v.Id, v.NameEn, v.NameLocal)).ToListAsync(ct);
        return rows.Count == 0 ? Results.Unauthorized() : Results.Ok(rows);
    }
    private static async Task<IResult> ReadAsync(Guid villageId, HttpContext http, VilloraDbContext db, StaffAccess staff, VillageStaffScope scope, CancellationToken ct)
    {
        await using var snapshot = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var actor = await staff.CurrentVillageAsync(http.Request.Cookies[StaffEndpoints.Cookie], false, ct);
        if (actor is null)
        {
            return Results.Unauthorized();
        }
        var view = await VillageDescriptions.ReadAsync(db, scope.Assigned(actor.UserId), villageId, ct);
        if (view is null)
        {
            return Results.NotFound();
        }
        http.Response.Headers.ETag = Tag(view);
        return Results.Ok(view);
    }
    private static async Task<IResult> UpdateAsync(Guid villageId, DescriptionUpdate input, [FromHeader(Name = "If-Match")] string? precondition,
        HttpContext http, VilloraDbContext db, StaffAccess staff, VillageStaffScope scope, TimeProvider clock, ISecurityEventRecorder audit, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var token = http.Request.Cookies[StaffEndpoints.Cookie];
        var actor = await staff.CurrentVillageAsync(token, true, ct);
        if (actor is null)
        {
            return Results.Unauthorized();
        }
        if (!await scope.PinAsync(actor.UserId, villageId, ct))
        {
            return Results.NotFound();
        }
        // Different staff may create the first description concurrently. Serialize even when no row exists yet.
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(861406, hashtext({villageId.ToString("N")}))", ct);
        var now = clock.GetUtcNow();
        if (!StaffAccess.IsCurrent(actor, token, now))
        {
            return Results.Unauthorized();
        }
        if (actor.AuthenticatedAt is not { } at || at > now || now - at > TimeSpan.FromMinutes(5))
        {
            return Problem(403, "recent_auth_required");
        }
        if (input.Description is not { Length: <= 2000 } text || text.Any(char.IsControl) || !StaffCommand.IsIdentifier(input.Reason))
        {
            return Problem(400, "invalid_description");
        }
        if (precondition is null)
        {
            return Problem(428, "precondition_required");
        }
        var current = await VillageDescriptions.ReadAsync(db, scope.Assigned(actor.UserId), villageId, ct);
        if (current is null || Tag(current) != precondition)
        {
            return Problem(412, "version_mismatch");
        }
        var view = await VillageDescriptions.SetAsync(db, villageId, text.Trim(), ct);
        audit.Record(db, new("village-description.update", "village-staff", actor.UserId.ToString("N"), "village-description",
            FormattableString.Invariant($"{villageId:N}/{view.Version}"), input.Reason, CorrelationId.Get(http)));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        http.Response.Headers.ETag = Tag(view);
        return Results.Ok(view);
    }
}
