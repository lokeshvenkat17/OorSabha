using Microsoft.AspNetCore.Http.Features;
using Villora.Api.Hosting;
using static Villora.Api.Identity.AuthEndpoints;
namespace Villora.Api.Community;

internal static class TextEndpoints
{
    private static RouteHandlerBuilder NoBody(this RouteHandlerBuilder route) => route.AddEndpointFilter((context, next) =>
        context.HttpContext.Features.Get<IHttpRequestBodyDetectionFeature>()?.CanHaveBody == true
            ? ValueTask.FromResult<object?>(Problem(400, "unexpected_body")) : next(context));
    internal static void MapTextParticipation(this RouteGroupBuilder v1)
    {
        var posts = v1.MapGroup("/villages/{villageId:guid}/posts").WithTags("Community participation")
            .RequireRateLimiting(RateLimitingSetup.Participation)
            .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(429);
        posts.AddEndpointFilter((context, next) => context.HttpContext.RequestServices.GetRequiredService<TextAccess>().Filter(context, next));
        const string post = "/{postId:guid}";
        const string comments = post + "/comments";
        const string comment = comments + "/{commentId:guid}";
        posts.MapGet("", (Guid villageId, int? limit, string? cursor, TextParticipation service, CancellationToken ct) => service.PageAsync(limit, cursor, ct))
            .WithName("ListVillagePosts").Produces<PagedResult<TextItem>>();
        posts.MapPost("", (Guid villageId, CreateText input, TextParticipation service, CancellationToken ct) => service.CreateAsync(input, ct))
            .WithName("CreateVillagePost").WithDescription("Publish 1–2000 characters of plain text. Send a new requestId UUID per creation; retry with the original UUID and body. A duplicate within two minutes returns 429. Cookie writes require same-origin CSRF.").Produces<ResourceReceipt>().ProducesProblem(409).ProducesProblem(415);
        posts.MapGet(comments, (Guid villageId, Guid postId, int? limit, string? cursor, TextParticipation service, CancellationToken ct) => service.PageAsync(limit, cursor, ct))
            .WithName("ListVillageComments").Produces<PagedResult<TextItem>>();
        posts.MapPost(comments, (Guid villageId, Guid postId, CreateText input, TextParticipation service, CancellationToken ct) => service.CreateAsync(input, ct))
            .WithName("CreateVillageComment").WithDescription("Publish 1–1000 characters of plain text on a visible post. Same requestId and body replay the original receipt.").Produces<ResourceReceipt>().ProducesProblem(409).ProducesProblem(415);
        posts.MapPut(post, (Guid villageId, Guid postId, EditText input, TextParticipation service, CancellationToken ct) => service.EditAsync(input, ct))
            .WithName("EditOwnVillagePost").Produces(204).ProducesProblem(415);
        posts.MapDelete(post, (Guid villageId, Guid postId, TextParticipation service, CancellationToken ct) => service.EditAsync(null, ct))
            .NoBody().WithName("DeleteOwnVillagePost").Produces(204);
        posts.MapPost(post + "/reports", (Guid villageId, Guid postId, FileTextReport input, TextParticipation service, CancellationToken ct) => service.ReportAsync(input, ct))
            .WithName("ReportVillagePost").WithSummary("File a private report. Category: spam, abuse, unsafe or other.")
            .Produces<ResourceReceipt>().ProducesProblem(409).ProducesProblem(415);
        posts.MapPut(comment, (Guid villageId, Guid postId, Guid commentId, EditText input, TextParticipation service, CancellationToken ct) => service.EditAsync(input, ct))
            .WithName("EditOwnVillageComment").Produces(204).ProducesProblem(415);
        posts.MapDelete(comment, (Guid villageId, Guid postId, Guid commentId, TextParticipation service, CancellationToken ct) => service.EditAsync(null, ct))
            .NoBody().WithName("DeleteOwnVillageComment").Produces(204);
        posts.MapPost(comment + "/reports", (Guid villageId, Guid postId, Guid commentId, FileTextReport input, TextParticipation service, CancellationToken ct) => service.ReportAsync(input, ct))
            .WithName("ReportVillageComment").WithSummary("File a private report. Category: spam, abuse, unsafe or other.")
            .Produces<ResourceReceipt>().ProducesProblem(409).ProducesProblem(415);
        posts.MapGet(post, (Guid villageId, Guid postId, TextParticipation service, CancellationToken ct) => service.DetailAsync(ct)).WithName("GetVillagePost").Produces<TextItem>();
        posts.MapPut(post + "/reaction", (Guid villageId, Guid postId, TextParticipation service, CancellationToken ct) => service.ReactAsync(true, ct)).NoBody().WithName("AcknowledgeVillagePost").Produces(204);
        posts.MapDelete(post + "/reaction", (Guid villageId, Guid postId, TextParticipation service, CancellationToken ct) => service.ReactAsync(false, ct)).NoBody().WithName("ClearVillagePostAcknowledgement").Produces(204);
    }
}
