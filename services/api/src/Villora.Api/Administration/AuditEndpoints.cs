using Villora.Api.Hosting;
using Villora.Api.Persistence;
namespace Villora.Api.Administration;

internal sealed record AuditEntry(string Kind, DateTimeOffset OccurredAt);
internal static class AuditEndpoints
{
    internal static void MapAuditEndpoints(this RouteGroupBuilder admin)
    {
        Describe(admin.MapGet("/audit", (int? limit, string? cursor, HttpContext http, StaffAccess staff, VillageStaffScope scope, VilloraDbContext db, PageCursors cursors, CancellationToken ct) =>
            AuditReadService.Read(null, limit ?? 20, cursor, http, staff, scope, db, cursors, ct)));
        Describe(admin.MapGet("/workspace/villages/{villageId:guid}/audit", (Guid villageId, int? limit, string? cursor, HttpContext http, StaffAccess staff, VillageStaffScope scope, VilloraDbContext db, PageCursors cursors, CancellationToken ct) =>
            AuditReadService.Read(villageId, limit ?? 20, cursor, http, staff, scope, db, cursors, ct))).ProducesProblem(404);
    }
    private static RouteHandlerBuilder Describe(RouteHandlerBuilder route) => route.WithDescription("Current staff cookie required. Returns selected administrative event kinds and times only, newest first. Limit 1–50.")
        .Produces<PagedResult<AuditEntry>>().ProducesProblem(400).ProducesProblem(401);
}
