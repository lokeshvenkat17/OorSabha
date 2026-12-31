using System.Text.Json.Serialization;
using Villora.Api.DirectoryContacts;
using Villora.Api.Hosting;
using Villora.Api.Identity;

namespace Villora.Api.Administration;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class StaffLogin
{
    public required string Name { get; init; }
    public required string Password { get; init; }
    public required string Code { get; init; }
}
internal sealed record StaffMe(string Name, string Role);

internal static class StaffEndpoints
{
    internal const string Cookie = "__Host-oorsabha_staff";
    internal static void MapStaffEndpoints(this RouteGroupBuilder v1)
    {
        var group = v1.MapGroup("/admin").WithTags("Staff administration");
        group.AddEndpointFilter(async (context, next) =>
        {
            var http = context.HttpContext;
            var config = http.RequestServices.GetRequiredService<IConfiguration>();
            var origin = config["Staff:Origin"];
            if (!http.Request.IsHttps || string.IsNullOrEmpty(config["Staff:KeyFile"]) || string.IsNullOrEmpty(origin)
                || !string.Equals("https://" + http.Request.Host.Value, origin, StringComparison.OrdinalIgnoreCase))
            {
                return Results.Unauthorized();
            }
            if (!HttpMethods.IsGet(http.Request.Method) && (http.Request.Headers.Origin.ToString() != origin
                || http.Request.Headers["X-Staff-Request"].ToString() != "1"
                || !http.RequestServices.GetRequiredService<CsrfProtection>().IsValid(http)))
            {
                return Results.StatusCode(403);
            }
            return await next(context);
        });
        group.MapVillageAdminEndpoints();
        group.MapAuditEndpoints();
        group.MapCommunityLifecycle();
        group.MapVillageWorkspace(v1);
        group.MapTextModeration();
        Villora.Api.Announcements.AnnouncementEndpoints.MapAnnouncements(group, v1);
        group.MapContacts(v1);
        static async Task<IResult> Login(StaffLogin input, StaffAccess staff, HttpContext http, bool village, CancellationToken ct)
        {
            if (!StaffCommand.IsIdentifier(input.Name) || input.Password is not { Length: > 0 and <= 128 }
                || input.Code is not { Length: 6 } || !input.Code.All(char.IsAsciiDigit))
            {
                return Results.Unauthorized();
            }
            var result = await staff.LoginAsync(input, CorrelationId.Get(http), village, ct);
            if (result is not { } session)
            {
                return Results.Unauthorized();
            }
            http.Response.Cookies.Append(Cookie, session.Token, SessionCookies.Options("/", session.End));
            return Results.NoContent();
        }
        foreach (var village in new[] { false, true })
        {
            group.MapPost(village ? "/workspace/login" : "/login", (StaffLogin input, StaffAccess staff, HttpContext http, CancellationToken ct) =>
                Login(input, staff, http, village, ct)).WithDescription("HTTPS same-origin only. Requires matching Origin, CSRF context token and X-Staff-Request: 1. Issues the __Host-oorsabha_staff HttpOnly cookie; no token in response body.")
            .Produces(204).ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(415);
        }
        group.MapGet("/me", async (HttpContext http, StaffAccess staff, CancellationToken ct) =>
            await staff.CurrentAsync(http.Request.Cookies[Cookie], ct) is { } me ? Results.Ok(me) : Results.Unauthorized())
            .WithDescription("Requires the current __Host-oorsabha_staff cookie over HTTPS. No bearer or resident credentials.")
            .Produces<StaffMe>().ProducesProblem(401);
        group.MapPost("/logout", async (StaffAccess staff, HttpContext http, CancellationToken ct) =>
        {
            if (!await staff.LogoutAsync(http.Request.Cookies[Cookie], CorrelationId.Get(http), ct))
            {
                return Results.Unauthorized();
            }
            http.Response.Cookies.Delete(Cookie, SessionCookies.Options("/", null));
            return Results.NoContent();
        }).WithDescription("Requires the current staff cookie, matching Origin, CSRF context token and X-Staff-Request: 1. Revokes and clears the cookie.")
            .Produces(204).ProducesProblem(401).ProducesProblem(403);
    }
}
