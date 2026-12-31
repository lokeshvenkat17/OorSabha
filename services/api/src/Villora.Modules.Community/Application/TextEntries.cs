using Microsoft.EntityFrameworkCore;
using Villora.Modules.Community.Domain;
namespace Villora.Modules.Community.Application;
/// <summary>Caller owns the transaction and verifies authority. Resident edits and staff decisions lock the same target.</summary>
public static class TextEntries
{
    public static IQueryable<CommunityText> ForUpdate(DbContext db, Guid villageId, Guid id) => db.Set<CommunityText>()
        .FromSqlInterpolated($"""SELECT * FROM community.entries WHERE "Id"={id} AND "VillageId"={villageId} FOR UPDATE""");
    /// <summary>Hide the locked target without destroying the reviewed text. Caller commits with the report decision and audit.</summary>
    public static void RemoveAfterReview(CommunityText locked, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(locked);
        locked.HiddenAt ??= at;
    }
}
