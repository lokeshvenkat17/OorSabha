using System.Data;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Villora.Api.Hosting;
using Villora.Api.Persistence;
namespace Villora.Api.Administration;

internal sealed record VillageAdminUser(Guid UserId, string DisplayName);
internal sealed record AssignmentChange(long Version, Guid? Added, Guid? Removed, string Actor, DateTimeOffset At, string Reason, string CorrelationId);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record ChangeRequest(Guid? Added, Guid? Removed, string Reason);
internal static class VillageAdminEndpoints
{
    internal static void MapVillageAdminEndpoints(this RouteGroupBuilder admin)
    {
        var group = admin.MapGroup("/villages/{villageId:guid}/admins");
        group.AddEndpointFilter(async (context, next) =>
        {
            var http = context.HttpContext;
            var services = http.RequestServices;
            var ct = http.RequestAborted;
            var write = HttpMethods.IsPost(http.Request.Method);
            var db = services.GetRequiredService<VilloraDbContext>();
            // A read must see the same revision for its ETag, authority, village and rows.
            await using var snapshot = write ? null : await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
            if (await services.GetRequiredService<StaffAccess>().CurrentPlatformAsync(http.Request.Cookies[StaffEndpoints.Cookie], ct) is null)
            {
                return Results.Unauthorized();
            }
            var service = services.GetRequiredService<VillageAdminManagement>();
            var villageId = Guid.Parse((string)http.Request.RouteValues["villageId"]!);
            if (!await service.PublishedAsync(villageId, ct))
            {
                return Results.NotFound();
            }
            return await next(context);
        });
        group.MapGet("/eligible", (Guid villageId, string q, VillageAdminManagement service, CancellationToken ct) => service.SearchAsync(villageId, q, ct))
            .WithSummary("Find at most 20 eligible residents by display-name prefix in this active published village")
            .Produces<VillageAdminUser[]>().ProducesProblem(400).ProducesProblem(401).ProducesProblem(404);
        group.MapGet("", (Guid villageId, string? cursor, int? limit, HttpContext http, VillageAdminManagement service, CancellationToken ct) =>
            service.ActiveAsync(villageId, cursor, limit ?? 20, http, ct))
            .WithSummary("List current assignments. ETag is the village assignment-set precondition.")
            .Produces<PagedResult<VillageAdminUser>>().ProducesProblem(400).ProducesProblem(401).ProducesProblem(404);
        group.MapGet("/history", (Guid villageId, string? cursor, int? limit, VillageAdminManagement service, CancellationToken ct) =>
            service.HistoryAsync(villageId, cursor, limit ?? 20, ct))
            .WithSummary("List village assignment changes, newest first (staff cookie required)")
            .Produces<PagedResult<AssignmentChange>>().ProducesProblem(400).ProducesProblem(401).ProducesProblem(404);
        group.MapPost("/changes", (Guid villageId, ChangeRequest input, [FromHeader(Name = "If-Match")] string? precondition,
            [FromHeader(Name = "Idempotency-Key")] string? key, HttpContext http, VillageAdminManagement service, CancellationToken ct) =>
            service.ChangeAsync(villageId, input, precondition, key, http, ct))
            .WithDescription("Grant (added), revoke (removed) or atomically replace (both). Requires staff cookie with MFA within five minutes, exact Origin, X-Staff-Request: 1, X-CSRF-Token with context cookie, quoted village ETag and random UUID Idempotency-Key. Reason is a ticket identifier.")
            .Produces<AssignmentChange>().ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404)
            .ProducesProblem(409).ProducesProblem(412).ProducesProblem(415).ProducesProblem(428);
    }
}
