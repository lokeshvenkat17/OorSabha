using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Villora.Api.Hosting;
using Villora.Api.Persistence;
using Villora.Modules.Community.Domain;
using Villora.Modules.Moderation;
using static Villora.Api.Identity.AuthEndpoints;
namespace Villora.Api.Community;

internal sealed partial class TextParticipation(VilloraDbContext db, TextAccess access, TimeProvider clock, PageCursors cursors)
{
    private Guid Actor => access.Actor;
    private Guid Village => access.Village;
    private DbSet<CommunityText> Entries => db.Set<CommunityText>();
    private static IResult Limited() => Problem(429, "participation_limited");
    // The access filter holds the actor's transaction lock. Unchanged retries do not spend quota.
    private async Task<bool> ConsumeAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var window = await db.Set<ParticipationWindow>().FindAsync([Actor], ct);
        if (window is null)
        {
            window = new() { UserId = Actor };
            db.Add(window);
        }
        if (window.Until <= now)
        {
            window.Until = now.AddHours(1);
            window.Used = 0;
        }
        return ++window.Used <= 60;
    }
    // Match the shared client's narrow no-contact-details policy even for direct API calls.
    [System.Text.RegularExpressions.GeneratedRegex(@"[\w.+-]+@[\w.-]+|(?:\+?\p{Nd}[ ().-]*){10,}", System.Text.RegularExpressions.RegexOptions.NonBacktracking)]
    private static partial System.Text.RegularExpressions.Regex ContactDetails();

    internal static string? Plain(string? raw, int max)
    {
        if (raw is null || raw.Length > max || raw.Any(c => char.IsControl(c) && c != '\n'))
        {
            return null;
        }
        var text = raw.Trim();
        return text.Length == 0 || ContactDetails().IsMatch(text.Normalize(NormalizationForm.FormKC)) ? null : text;
    }
    internal async Task<IResult> CreateAsync(CreateText input, CancellationToken ct)
    {
        var parent = access.Post?.Id;
        var body = Plain(input.Body, parent.HasValue ? 1000 : 2000);
        if (body is null || input.RequestId == Guid.Empty)
        {
            return Problem(400, "invalid_text");
        }
        var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(body)));
        var existing = await Entries.SingleOrDefaultAsync(x => x.AuthorId == Actor && x.RequestId == input.RequestId, ct);
        if (existing is not null)
        {
            return existing.VillageId == Village && existing.ParentId == parent && existing.OriginalDigest == digest && existing.HiddenAt == null
                ? Results.Ok(new ResourceReceipt(existing.Id)) : Problem(409, "request_conflict");
        }
        var now = clock.GetUtcNow();
        if (await Entries.AnyAsync(x => x.AuthorId == Actor && x.VillageId == Village && x.ParentId == parent && x.CreatedAt >= now.AddMinutes(-2) && x.OriginalDigest == digest, ct)
            || !await ConsumeAsync(ct))
        {
            return Limited();
        }
        var id = Guid.CreateVersion7();
        db.Add(new CommunityText
        {
            Id = id,
            AuthorId = Actor,
            VillageId = Village,
            ParentId = parent,
            RequestId = input.RequestId,
            Body = body,
            OriginalDigest = digest,
            CreatedAt = now
        });
        return Results.Ok(new ResourceReceipt(id));
    }
    internal async Task<IResult> EditAsync(EditText? edit, CancellationToken ct)
    {
        var entry = access.Target!;
        if (entry.AuthorId != Actor)
        {
            return Problem(404, "not_found");
        }
        var body = Plain(edit?.Body, entry.ParentId.HasValue ? 1000 : 2000);
        if (edit is not null && body is null)
        {
            return Problem(400, "invalid_text");
        }
        if (body == entry.Body)
        {
            return Results.NoContent();
        }
        if (!await ConsumeAsync(ct))
        {
            return Limited();
        }
        if (body is null)
        {
            entry.HiddenAt = clock.GetUtcNow();
            entry.Body = string.Empty;
        }
        else
        {
            entry.Body = body;
            entry.EditedAt = clock.GetUtcNow();
        }
        return Results.NoContent();
    }
    internal async Task<IResult> ReactAsync(bool set, CancellationToken ct)
    {
        var post = access.Post!.Id;
        var row = await db.Set<Acknowledgement>().FindAsync([post, Actor], ct);
        if (set != (row is not null))
        {
            if (!await ConsumeAsync(ct))
            {
                return Limited();
            }
            if (set)
            {
                db.Add(new Acknowledgement { PostId = post, UserId = Actor });
            }
            else
            {
                db.Remove(row!);
            }
        }
        return Results.NoContent();
    }
    internal async Task<IResult> ReportAsync(FileTextReport input, CancellationToken ct)
    {
        if (input.RequestId == Guid.Empty || input.Category is not ("spam" or "abuse" or "unsafe" or "other"))
        {
            return Problem(400, "invalid_report");
        }
        var target = access.Target!.Id;
        var reports = db.Set<TextReport>();
        var prior = await reports.SingleOrDefaultAsync(r => r.ReporterId == Actor && r.RequestId == input.RequestId, ct);
        if (prior is not null)
        {
            return prior.TargetId == target && prior.Category == input.Category ? Results.Ok(new ResourceReceipt(prior.Id)) : Problem(409, "request_conflict");
        }
        if (await reports.AnyAsync(r => r.ReporterId == Actor && r.TargetId == target && r.Decision == null, ct))
        {
            return Problem(409, "already_reported");
        }
        if (!await ConsumeAsync(ct))
        {
            return Limited();
        }
        var id = Guid.CreateVersion7();
        db.Add(new TextReport { Id = id, VillageId = Village, TargetId = target, ReporterId = Actor, RequestId = input.RequestId, Category = input.Category, CreatedAt = clock.GetUtcNow() });
        return Results.Ok(new ResourceReceipt(id));
    }
    private IQueryable<TextItem> Project(IQueryable<CommunityText> rows) => rows.Select(x => new TextItem(x.Id, x.Body, x.CreatedAt, x.EditedAt, x.AuthorId == Actor,
        Entries.Count(c => c.ParentId == x.Id && c.HiddenAt == null), db.Set<Acknowledgement>().Count(r => r.PostId == x.Id),
        db.Set<Acknowledgement>().Any(r => r.PostId == x.Id && r.UserId == Actor)));
    internal async Task<IResult> DetailAsync(CancellationToken ct) => Results.Ok(await Project(Entries.Where(x => x.Id == access.Post!.Id)).SingleAsync(ct));
    internal async Task<IResult> PageAsync(int? limit, string? cursor, CancellationToken ct)
    {
        var parent = access.Post?.Id;
        var page = new TextPage(cursors, $"entries:{Actor:N}:{Village:N}:{parent:N}", limit, cursor);
        if (!page.Valid)
        {
            return Problem(400, "invalid_page");
        }
        var query = Entries.Where(x => x.VillageId == Village && x.HiddenAt == null && x.ParentId == parent);
        if (page.Id is Guid id)
        {
            query = query.Where(x => x.CreatedAt < page.Time || x.CreatedAt == page.Time && x.Id.CompareTo(id) < 0);
        }
        var rows = await Project(query.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).Take(page.Limit + 1)).ToListAsync(ct);
        return page.Result(rows, x => x.CreatedAt, x => x.Id);
    }
}
