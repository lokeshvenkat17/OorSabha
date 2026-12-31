using Microsoft.EntityFrameworkCore;
namespace Villora.Modules.Directory;

public sealed record ContactFields(string Category, string Institution, string OfficeLandline, string SourceUrl, string PublicationBasis,
    DateTimeOffset NextReviewAt, DateTimeOffset ExpiresAt);
public sealed record ContactChange(ContactRevision? Revision, string? Error);
public static class InstitutionalContacts
{
    // Caller holds the contact lock, has validated the payload and pinned village authority, and commits the audit with the change.
    public static async Task<ContactChange> ApplyAsync(DbContext db, Guid village, Guid id, Guid actor, string action,
        ContactFields? draft, long expectedVersion, DateTimeOffset now, CancellationToken ct)
    {
        var rows = db.Set<ContactRevision>().Where(r => r.VillageId == village).Where(r => r.ContactId == id);
        var current = await rows.OrderByDescending(r => r.Revision).FirstOrDefaultAsync(ct);
        if (current == null && (draft == null || expectedVersion != 0))
        {
            return new(null, "not_found");
        }
        if (expectedVersion != (current?.Version ?? 0))
        {
            return new(null, "version_mismatch");
        }
        if (draft != null)
        {
            if (current?.State is "draft" or "reviewed")
            {
                current.State = "superseded";
            }
            current = new ContactRevision
            {
                VillageId = village,
                ContactId = id,
                Revision = (current?.Revision ?? 0) + 1,
                Author = actor,
                Category = draft.Category,
                Institution = draft.Institution,
                OfficeLandline = draft.OfficeLandline,
                PublicationBasis = draft.PublicationBasis,
                SourceUrl = draft.SourceUrl,
                NextReviewAt = draft.NextReviewAt.ToUniversalTime(),
                ExpiresAt = draft.ExpiresAt.ToUniversalTime()
            };
            db.Add(current);
        }
        else if (action == "withdraw" && current!.State != "withdrawn")
        {
            await rows.Where(r => r.State == "published").ExecuteUpdateAsync(s => s.SetProperty(r => r.State, "withdrawn"), ct);
            current.State = "withdrawn";
        }
        else if (current!.NextReviewAt <= now || current.ExpiresAt <= now)
        {
            return new(null, "contact_expired");
        }
        else if (action == "review" && current.State == "draft")
        {
            if (current.Author == actor)
            {
                return new(null, "independent_review_required");
            }
            current.Reviewer = actor;
            current.ReviewedAt = now;
            current.State = "reviewed";
        }
        else if (action == "publish" && current.State == "reviewed")
        {
            await rows.Where(r => r.State == "published").ExecuteUpdateAsync(s => s.SetProperty(r => r.State, "superseded"), ct);
            current.State = "published";
        }
        else
        {
            return new(null, "invalid_contact_transition");
        }
        current.Version = expectedVersion + 1;
        return new(current, null);
    }
}
