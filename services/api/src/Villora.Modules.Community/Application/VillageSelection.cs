using Microsoft.EntityFrameworkCore;
using Villora.Modules.Community.Domain;
namespace Villora.Modules.Community.Application;
/// <summary>Actor IDs come from a validated session. Eligible village IDs are a live database query.</summary>
public sealed class VillageSelection(DbContext db, IQueryable<Guid> eligibleVillages, Func<Guid, CancellationToken, Task> pinVillage)
{
    private IQueryable<Guid> AccessibleVillages(Guid actorId) => db.Set<ResidentRelationship>()
        .Where(r => r.UserId == actorId && r.RevokedAt == null && eligibleVillages.Contains(r.VillageId))
        .Select(r => r.VillageId);

    /// <summary>Check the resource's village, independently of the user's presentation preference.</summary>
    public Task<bool> HasResidentAccessAsync(Guid actorId, Guid resourceVillageId, CancellationToken ct) =>
        AccessibleVillages(actorId).ContainsAsync(resourceVillageId, ct);

    public Task<Guid?> GetAsync(Guid actorId, CancellationToken ct)
    {
        var accessible = AccessibleVillages(actorId);
        return db.Set<VillagePreference>()
            .Where(p => p.UserId == actorId && accessible.Contains(p.VillageId))
            .Select(p => (Guid?)p.VillageId).SingleOrDefaultAsync(ct);
    }

    public async Task<bool> SelectAsync(Guid actorId, Guid villageId, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await pinVillage(villageId, ct);
        if (!await eligibleVillages.ContainsAsync(villageId, ct))
        {
            return false;
        }
        // Never reactivate an existing revoked relationship, even on a retry.
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO community.residents (user_id, village_id) VALUES ({actorId}, {villageId})
            ON CONFLICT (user_id, village_id) DO NOTHING
            """, ct);
        if (!await HasResidentAccessAsync(actorId, villageId, ct))
        {
            return false;
        }
        // The account primary key serializes competing switches. Replays avoid rewriting the row.
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO community.village_preferences AS p (user_id, village_id) VALUES ({actorId}, {villageId})
            ON CONFLICT (user_id) DO UPDATE SET village_id = EXCLUDED.village_id
            WHERE p.village_id <> EXCLUDED.village_id
            """, ct);
        await tx.CommitAsync(ct);
        return true;
    }
}
