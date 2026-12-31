using Microsoft.EntityFrameworkCore;
using Villora.Modules.Community.Domain;
namespace Villora.Modules.Community.Application;

public sealed record DescriptionView(Guid VillageId, string Description, long Version);
public static class VillageDescriptions
{
    // Callers supply a query scoped to the current authorized/public village ids.
    public static Task<DescriptionView?> ReadAsync(DbContext db, IQueryable<Guid> scope, Guid village, CancellationToken ct) =>
        (from id in scope
         where id == village
         join d in db.Set<VillageDescription>() on id equals d.VillageId into descriptions
         from d in descriptions.DefaultIfEmpty()
         select new DescriptionView(id, d == null ? "" : d.Description, d == null ? 0 : d.Version)).SingleOrDefaultAsync(ct);

    // Caller holds the village write lock and commits with its authorization decision and audit.
    public static async Task<DescriptionView> SetAsync(DbContext db, Guid village, string text, CancellationToken ct)
    {
        var row = await db.Set<VillageDescription>().SingleOrDefaultAsync(x => x.VillageId == village, ct);
        if (row is null)
        {
            row = new() { VillageId = village, Description = text };
            db.Add(row);
        }
        row.Description = text;
        row.Version++;
        return new(village, text, row.Version);
    }
}
