using Microsoft.EntityFrameworkCore;
using Villora.Api.Community;
using Villora.Api.Persistence;
using Villora.Modules.Administration.Domain;
using Villora.Modules.Community.Domain;
using Villora.Modules.Geography.Reading;
using Villora.Modules.Identity.Domain;
namespace Villora.Api.Administration;

internal sealed class VillageStaffScope(VilloraDbContext db, PublicationScope publication, ActiveVillageCodes active)
{
    internal IQueryable<Guid> Published => GeographyReader.PublishedVillageIds(db, publication, active.Codes);
    internal IQueryable<Guid> Assigned(Guid user) => from a in db.Set<VillageAdmin>()
                                                     join r in db.Set<ResidentRelationship>() on new { a.UserId, a.VillageId } equals new { r.UserId, r.VillageId }
                                                     join u in db.Set<User>() on a.UserId equals u.Id
                                                     where a.UserId == user && r.RevokedAt == null && u.Status == UserStatus.Active
                                                         && db.Set<Enrollment>().Any(e => e.UserId == user && e.RevokedAt == null) && Published.Contains(a.VillageId)
                                                     select a.VillageId;

    // READ COMMITTED: first lock the decision inputs, then evaluate current eligibility in a fresh statement.
    // Take only shared locks on the grant, account, enrollment, relationship and LGD hierarchy.
    internal async Task<bool> PinAsync(Guid user, Guid? target, CancellationToken ct)
    {
        var village = target ?? await Assigned(user).Order().FirstOrDefaultAsync(ct);
        var locked = await db.Database.SqlQuery<int>($"""
            SELECT 1 AS "Value" FROM administration.village_admins a
            JOIN identity.users u ON u.id=a."UserId" JOIN identity.enrollments e ON e.user_id=u.id
            JOIN community.residents r ON r.user_id=u.id AND r.village_id=a."VillageId"
            JOIN geo.revenue_villages v ON v.id=a."VillageId" JOIN geo.subdistricts m ON m.id=v.subdistrict_id
            JOIN geo.districts d ON d.id=m.district_id JOIN geo.states s ON s.id=d.state_id
            WHERE u.id={user} AND v.id={village} AND u.status={UserStatus.Active} AND r.revoked_at IS NULL AND e.revoked_at IS NULL
            FOR SHARE OF a,u,e,r,v,m,d,s
            """).ToListAsync(ct);
        return locked.Count > 0 && await Assigned(user).ContainsAsync(village, ct);
    }
}
