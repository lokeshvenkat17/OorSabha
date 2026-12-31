using System.Data;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Villora.Api.Hosting;
using Villora.Api.Persistence;
using Villora.Modules.Administration.Domain;
using Villora.Modules.Geography.Domain;
using Villora.Modules.Identity.Application;
using static Villora.Api.Identity.AuthEndpoints;
namespace Villora.Api.Administration;

internal sealed record CommunityLifecycleView(Guid VillageId, string LgdCode, string NameEn, string State, long Version);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record CommunityTransition(string State, string Reason);
internal static class CommunityLifecycleEndpoints
{
    private static string Tag(CommunityLifecycleView view) => FormattableString.Invariant($"\"community:{view.VillageId:N}:{view.Version}\"");
    internal static void MapCommunityLifecycle(this RouteGroupBuilder admin)
    {
        var group = admin.MapGroup("/communities");
        group.AddEndpointFilter(async (context, next) =>
        {
            var http = context.HttpContext;
            http.Response.Headers.CacheControl = "no-store";
            if (!HttpMethods.IsGet(http.Request.Method))
            {
                return await next(context); // Transition authenticates under the platform lock.
            }
            var services = http.RequestServices;
            var ct = http.RequestAborted;
            var db = services.GetRequiredService<VilloraDbContext>();
            await using var snapshot = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
            return await services.GetRequiredService<StaffAccess>().CurrentPlatformAsync(http.Request.Cookies[StaffEndpoints.Cookie], ct) is null
                ? Results.Unauthorized() : await next(context);
        });
        group.MapGet("", async (CommunityScope scope, VilloraDbContext db, CancellationToken ct) =>
            Results.Ok(await Views(scope.Candidates, db).ToListAsync(ct)))
            .WithSummary("PlatformAdmin: list owner-approved communities in current LGD scope (at most three)")
            .Produces<CommunityLifecycleView[]>().ProducesProblem(401);
        group.MapGet("/{villageId:guid}", async (Guid villageId, CommunityScope scope, VilloraDbContext db, HttpContext http, CancellationToken ct) =>
            await Views(scope.Candidates.Where(id => id == villageId), db).SingleOrDefaultAsync(ct) is { } view ? WithTag(http, view) : Results.NotFound())
            .WithSummary("PlatformAdmin: read effective lifecycle and ETag. Version zero is the configured active-public default.")
            .Produces<CommunityLifecycleView>().ProducesProblem(401).ProducesProblem(404);
        group.MapPut("/{villageId:guid}", TransitionAsync)
            .WithDescription("PlatformAdmin cookie with MFA within five minutes, exact staff Origin, X-Staff-Request and CSRF headers, quoted If-Match ETag and reason ticket required. Change active-public to active-unpublished or suspended; active-unpublished to draft, active-public or suspended; draft or suspended to active-unpublished. Only active-public permits resident access and public reads. No grant or content is deleted.")
            .Produces<CommunityLifecycleView>().ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404)
            .ProducesProblem(409).ProducesProblem(412).ProducesProblem(415).ProducesProblem(428);
    }
    private static IQueryable<CommunityLifecycleView> Views(IQueryable<Guid> candidates, VilloraDbContext db) =>
        from village in db.Set<RevenueVillage>()
        where candidates.Contains(village.Id)
        join row in db.Set<CommunityLifecycle>() on village.Id equals row.VillageId into overrides
        from lifecycle in overrides.DefaultIfEmpty()
        orderby village.LgdCode
        select new CommunityLifecycleView(village.Id, village.LgdCode, village.NameEn,
            lifecycle == null ? CommunityLifecycle.Public : lifecycle.State, lifecycle == null ? 0 : lifecycle.Version);
    private static IResult WithTag(HttpContext http, CommunityLifecycleView view)
    {
        http.Response.Headers.ETag = Tag(view);
        return Results.Ok(view);
    }
    private static async Task<IResult> TransitionAsync(Guid villageId, CommunityTransition input, [FromHeader(Name = "If-Match")] string? precondition,
        CommunityScope scope, VilloraDbContext db, HttpContext http, StaffAccess staff, TimeProvider clock, ISecurityEventRecorder audit, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var token = http.Request.Cookies[StaffEndpoints.Cookie];
        var actor = await staff.LockAsync(ct);
        if (!StaffAccess.IsCurrent(actor, token, clock.GetUtcNow()))
        {
            return Results.Unauthorized();
        }
        await scope.PinTransitionAsync(villageId, ct);
        var now = clock.GetUtcNow();
        if (!StaffAccess.IsCurrent(actor, token, now))
        {
            return Results.Unauthorized();
        }
        if (actor!.AuthenticatedAt is not { } at || at > now || now - at > TimeSpan.FromMinutes(5))
        {
            return Problem(403, "recent_auth_required");
        }
        if (precondition == null)
        {
            return Problem(428, "precondition_required");
        }
        if (!StaffCommand.IsIdentifier(input.Reason) || input.State is not (CommunityLifecycle.Draft or CommunityLifecycle.Unpublished or CommunityLifecycle.Public or CommunityLifecycle.Suspended))
        {
            return Problem(400, "invalid_transition_request");
        }
        var current = await Views(scope.Candidates.Where(id => id == villageId), db).SingleOrDefaultAsync(ct);
        if (current is null)
        {
            return Results.NotFound();
        }
        if (Tag(current) != precondition)
        {
            return Problem(412, "version_mismatch");
        }
        if (!CommunityLifecycle.CanTransition(current.State, input.State))
        {
            return Problem(409, "invalid_transition");
        }
        var row = await db.Set<CommunityLifecycle>().FindAsync([villageId], ct);
        if (row is null)
        {
            row = new() { VillageId = villageId, State = input.State };
            db.Add(row);
        }
        row.State = input.State;
        row.Version = current.Version + 1;
        audit.Record(db, new("community." + input.State, "staff", actor.Name, "community", FormattableString.Invariant($"{villageId:N}/{row.Version}/{current.State}"), input.Reason, CorrelationId.Get(http)));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return WithTag(http, current with { State = row.State, Version = row.Version });
    }
}
