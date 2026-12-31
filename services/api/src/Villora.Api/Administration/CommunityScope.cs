using Microsoft.EntityFrameworkCore;
using Villora.Api.Community;
using Villora.Api.Persistence;
using Villora.Modules.Administration.Domain;
using Villora.Modules.Geography.Reading;
namespace Villora.Api.Administration;

internal sealed class CommunityScope(VilloraDbContext db, PublicationScope geography, ActiveVillageCodes ceiling)
{
    internal IQueryable<Guid> Candidates => GeographyReader.PublishedVillageIds(db, geography, ceiling.Codes);
    private IQueryable<CommunityLifecycle> Overrides => db.Set<CommunityLifecycle>();
    internal IQueryable<Guid> Active => Candidates.Where(id => !Overrides.Any(row => row.VillageId == id &&
        row.State != CommunityLifecycle.Public && row.State != CommunityLifecycle.Unpublished));
    internal IQueryable<Guid> Public => Candidates.Where(id => !Overrides.Any(row => row.VillageId == id && row.State != CommunityLifecycle.Public));

    // Under READ COMMITTED, lock the stable village row (even before the first override), then query
    // effective eligibility in a fresh statement. Pin parents against concurrent LGD retirement as well.
    internal Task PinAsync(Guid village, CancellationToken ct) => db.Database.ExecuteSqlInterpolatedAsync($"""
        SELECT v.id FROM geo.revenue_villages v JOIN geo.subdistricts m ON m.id=v.subdistrict_id
        JOIN geo.districts d ON d.id=m.district_id JOIN geo.states s ON s.id=d.state_id
        WHERE v.id={village} FOR SHARE OF v,m,d,s
        """, ct);
    internal Task PinTransitionAsync(Guid village, CancellationToken ct) => db.Database.ExecuteSqlInterpolatedAsync($"""
        SELECT v.id FROM geo.revenue_villages v JOIN geo.subdistricts m ON m.id=v.subdistrict_id
        JOIN geo.districts d ON d.id=m.district_id JOIN geo.states s ON s.id=d.state_id
        WHERE v.id={village} FOR NO KEY UPDATE OF v FOR SHARE OF m,d,s
        """, ct);
}
