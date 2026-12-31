using System.Text.Json.Serialization;
using Villora.Api.Community;
using Villora.Api.Hosting;
namespace Villora.Api.Announcements;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record NoticeFields(string Language, string Title, string Body, DateTimeOffset? EffectiveAt, DateTimeOffset? ExpiresAt);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record CreateNotice(Guid RequestId, NoticeFields Fields);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record EditNotice(int ExpectedVersion, NoticeFields Fields);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record NoticeVersion(int ExpectedVersion);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record NoticeDecision(int ExpectedVersion, string Reason);
internal sealed record NoticeReceipt(Guid Id, string Status, int Version);
internal sealed record SubmissionItem(Guid Id, string Status, int Version, string Source, NoticeFields Fields, string? RejectionReason, DateTimeOffset CreatedAt);
internal sealed record ReleasedItem(Guid Id, string Status, string Source, NoticeFields Fields, DateTimeOffset PublishedAt);
internal sealed record QueueCount(int Count);
internal static class AnnouncementEndpoints
{
    internal static void MapAnnouncements(this RouteGroupBuilder admin, RouteGroupBuilder v1)
    {
        const string root = "/villages/{villageId:guid}/announcements";
        const string item = "/{id:guid}";
        v1.MapGet(root, (Guid villageId, Guid? noticeId, int? limit, string? cursor, HttpContext http, AnnouncementService service, CancellationToken ct) => service.Public(villageId, noticeId, limit, cursor, http, ct))
            .WithTags("Announcements").WithName("ListPublishedAnnouncements").Produces<PagedResult<ReleasedItem>>().ProducesProblem(400).ProducesProblem(404).ProducesProblem(429).RequireRateLimiting(RateLimitingSetup.GeographyBrowse);
        var own = v1.MapGroup(root).WithTags("Announcements").RequireRateLimiting(RateLimitingSetup.Participation)
            .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(429);
        own.AddEndpointFilter((context, next) => context.HttpContext.RequestServices.GetRequiredService<TextAccess>().Filter(context, next));
        own.MapGet("/mine", (Guid villageId, int? limit, string? cursor, AnnouncementService service, TextAccess access, CancellationToken ct) => service.Page(villageId, access.Actor, false, limit, cursor, ct)).WithName("ListOwnAnnouncements").Produces<PagedResult<SubmissionItem>>();
        Write(own.MapPost("", (Guid villageId, CreateNotice input, AnnouncementService service, TextAccess access, CancellationToken ct) => service.Create(villageId, access.Actor, input, ct))).WithName("CreateAnnouncementDraft");
        Write(own.MapPut(item, (Guid villageId, Guid id, EditNotice input, AnnouncementService service, TextAccess access, CancellationToken ct) => service.ChangeOwn(villageId, access.Actor, id, "edit", input.ExpectedVersion, input.Fields, ct))).WithName("EditAnnouncementDraft");
        foreach (var action in new[] { "submit", "cancel" })
        {
            Write(own.MapPost(item + "/" + action, (Guid villageId, Guid id, NoticeVersion input, AnnouncementService service, TextAccess access, CancellationToken ct) => service.ChangeOwn(villageId, access.Actor, id, action, input.ExpectedVersion, null, ct)));
        }
        var queue = admin.MapGroup("/workspace" + root).WithTags("Announcement review").ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404);
        queue.MapGet("", (Guid villageId, int? limit, string? cursor, HttpContext http, AnnouncementService service, CancellationToken ct) => service.Queue(villageId, limit, cursor, false, http, ct)).WithName("ListAnnouncementQueue").Produces<PagedResult<SubmissionItem>>();
        queue.MapGet("/count", (Guid villageId, HttpContext http, AnnouncementService service, CancellationToken ct) => service.Queue(villageId, null, null, true, http, ct)).WithName("CountAnnouncementQueue").Produces<QueueCount>();
        foreach (var action in new[] { "approve", "reject", "publish", "archive" })
        {
            Write(queue.MapPost(item + "/" + action, (Guid villageId, Guid id, NoticeDecision input, HttpContext http, AnnouncementService service, CancellationToken ct) => service.Decide(villageId, id, action, input, http, ct)))
                .WithDescription("Current village staff session, same-origin staff CSRF headers, MFA within five minutes, expectedVersion and reason identifier required. Rejection reasons: inaccurate, unclear, out-of-scope or private-information.");
        }
    }
    private static RouteHandlerBuilder Write(RouteHandlerBuilder builder) => builder.Produces<NoticeReceipt>().ProducesProblem(409).ProducesProblem(415);
}
