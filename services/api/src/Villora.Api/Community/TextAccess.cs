using System.Data;
using Microsoft.EntityFrameworkCore;
using Villora.Api.Administration;
using Villora.Api.Identity;
using Villora.Api.Persistence;
using Villora.Modules.Community.Application;
using Villora.Modules.Community.Domain;
using Villora.Modules.Identity.Application;
using static Villora.Api.Identity.AuthEndpoints;
namespace Villora.Api.Community;

internal sealed class TextAccess(VilloraDbContext db, CommunityScope community, VillageSelection residents, SessionService sessions, CsrfProtection csrf)
{
    internal Guid Actor { get; private set; }
    internal Guid Village { get; private set; }
    internal CommunityText? Post { get; private set; }
    internal CommunityText? Comment { get; private set; }
    internal CommunityText? Target => Comment ?? Post;
    internal async ValueTask<object?> Filter(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        var ct = http.RequestAborted;
        http.Response.Headers.CacheControl = "no-store";
        Guid? Route(string name) => http.Request.RouteValues[name] is string s ? Guid.Parse(s) : null;
        Village = Route("villageId")!.Value;
        bool write = !HttpMethods.IsGet(http.Request.Method);
        await using var tx = await db.Database.BeginTransactionAsync(write ? IsolationLevel.ReadCommitted : IsolationLevel.RepeatableRead, ct);
        var auth = await SessionAuthentication.AuthenticateAsync(http, db, sessions, csrf, ct);
        if (auth.Problem is not null)
        {
            return auth.Problem;
        }
        Actor = auth.Actor!.UserId;
        if (write)
        {
            // Serialize the actor's idempotency keys, duplicate checks and budget (even the first write).
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(861407, hashtext({Actor.ToString("N")}))", ct);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                SELECT s.id FROM identity.sessions s JOIN identity.users u ON u.id=s.user_id
                WHERE s.id={auth.Actor.SessionId} AND u.id={Actor} FOR SHARE OF s,u
                """, ct);
            await community.PinAsync(Village, ct);
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT user_id FROM community.residents WHERE user_id={Actor} AND village_id={Village} FOR SHARE", ct);
        }
        if (!await residents.HasResidentAccessAsync(Actor, Village, ct))
        {
            return Problem(404, "not_found");
        }
        if (Route("postId") is Guid post)
        {
            // Parent first for all interactions: deletion/removal and child writes cannot pass one another.
            Post = await Entry(post, null, write, ct);
            if (Post is null)
            {
                return Problem(404, "not_found");
            }
            if (Route("commentId") is Guid comment)
            {
                Comment = await Entry(comment, post, write, ct);
                if (Comment is null)
                {
                    return Problem(404, "not_found");
                }
            }
        }
        if (write && (await SessionAuthentication.AuthenticateAsync(http, db, sessions, csrf, ct)).Problem is { } stale)
        {
            return stale;
        }
        var result = await next(context);
        if (write && result is IStatusCodeHttpResult { StatusCode: >= 200 and < 300 })
        {
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        return result;
    }
    private Task<CommunityText?> Entry(Guid id, Guid? parent, bool pin, CancellationToken ct)
    {
        var entries = db.Set<CommunityText>();
        IQueryable<CommunityText> query = pin ? TextEntries.ForUpdate(db, Village, id) : entries;
        return query.SingleOrDefaultAsync(x => x.Id == id && x.VillageId == Village && x.ParentId == parent && x.HiddenAt == null, ct);
    }
}
