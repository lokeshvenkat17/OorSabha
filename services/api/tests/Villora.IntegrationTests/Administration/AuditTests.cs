using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Villora.Api.Persistence;
using Villora.Modules.Administration.Domain;
using Villora.Modules.Audit.Domain;
namespace Villora.IntegrationTests.Administration;

public sealed partial class StaffTests
{
    [Fact]
    public async Task Audit_pages_project_only_known_kinds_and_recheck_authority_before_every_cursor()
    {
        var (villages, users, platform) = await SetupRoles();
        var village = villages["700001"];
        var other = villages["700002"];
        await Grant(village, users[0].UserId, platform);
        var cookie = await ContactStaff(users[0].UserId, "audit-staff");
        var lifecycle = $"{Admin}/communities/{other}";
        await SetState(other, platform, CommunityLifecycle.Unpublished, await Etag(lifecycle, platform));
        var route = $"{Workspace}/{village}/audit";
        const string global = Admin + "/audit";
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VilloraDbContext>();
        void Seed(string action, string type, string target, string actor = "village-staff") => db.Add(new SecurityEvent
        {
            Id = Guid.NewGuid(),
            OccurredAt = _clock.Now,
            Action = action,
            ActorKind = actor,
            ActorId = "private-credential",
            TargetType = type,
            TargetId = target,
            Reason = "private-cli-reason",
            CorrelationId = "private-correlation",
        });
        Seed("village-description.update", "village-description", $"{village:N}/1");
        Seed("directory.publish", "office-contact", $"{village:N}/{Guid.NewGuid():N}/3");
        Seed("directory.review", "office-contact", $"{other:N}/{Guid.NewGuid():N}/2");
        Seed("directory.withdraw", "office-contact", $"{village:N}/private");
        Seed("directory.publish", "report", $"{village:N}/{Guid.NewGuid():N}/3");
        Seed("report.created", "office-contact", $"{village:N}/{Guid.NewGuid():N}/3");
        Seed("directory.draft", "office-contact", $"{village:N}/{Guid.NewGuid():N}/1", "operator");
        await db.SaveChangesAsync(Ct);
        async Task<(List<string> Kinds, string? Next)> Page(string path, string auth)
        {
            using var response = await Send(HttpMethod.Get, path, cookie: auth);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.True(response.Headers.CacheControl?.NoStore);
            var json = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
            List<string> kinds = [];
            foreach (var item in json.GetProperty("items").EnumerateArray())
            {
                Assert.Equal(["kind", "occurredAt"], item.EnumerateObject().Select(p => p.Name).Order());
                kinds.Add(item.GetProperty("kind").GetString()!);
            }
            var page = json.GetProperty("page");
            var next = page.GetProperty("nextCursor").GetString();
            Assert.Equal(next is not null, page.GetProperty("hasMore").GetBoolean());
            return (kinds, next);
        }
        async Task Status(string path, string auth, HttpStatusCode expected) => Assert.Equal(expected, (await Send(HttpMethod.Get, path, cookie: auth)).StatusCode);
        var (first, next) = await Page(route + "?limit=1", cookie);
        Assert.NotNull(next);
        var after = "?limit=1&cursor=" + Uri.EscapeDataString(next);
        var (second, end) = await Page(route + after, cookie);
        Assert.Null(end);
        Assert.Equal(["directory.publish", "village-description.update"], first.Concat(second).Order());
        Assert.Equal(["community.active-unpublished", "directory.publish", "directory.review", "staff.bootstrap", "village-admin.grant", "village-description.update"], (await Page(global, platform)).Kinds.Order());
        var platformRows = (await Page(global, platform)).Kinds;
        var (latest, platformNext) = await Page(global + "?limit=2", platform);
        Assert.NotNull(platformNext);
        var platformAfter = "?cursor=" + Uri.EscapeDataString(platformNext);
        var (older, platformEnd) = await Page(global + platformAfter, platform);
        Assert.Null(platformEnd);
        Assert.Equal(platformRows, latest.Concat(older));
        await Status(route + platformAfter, cookie, HttpStatusCode.BadRequest);
        await Status(global + after, platform, HttpStatusCode.BadRequest);
        await Status(route + "?cursor=bad", cookie, HttpStatusCode.BadRequest);
        await Status(route + "?limit=51", cookie, HttpStatusCode.BadRequest);
        _client.DefaultRequestHeaders.Authorization = new("Bearer", users[0].AccessKey);
        await Status(global, "", HttpStatusCode.Unauthorized);
        await Status(route, "", HttpStatusCode.Unauthorized);
        await Status(global, cookie, HttpStatusCode.Unauthorized);
        await Status(route, platform, HttpStatusCode.Unauthorized);
        await Status($"{Workspace}/{other}/audit" + after, cookie, HttpStatusCode.NotFound);
        await db.Set<VillageAdmin>().Where(a => a.VillageId == village).ExecuteDeleteAsync(Ct);
        await Status(route + after, cookie, HttpStatusCode.NotFound);
        await db.Set<PlatformStaff>().ExecuteUpdateAsync(s => s.SetProperty(a => a.Revoked, true), Ct);
        await Status(global + platformAfter, platform, HttpStatusCode.Unauthorized);
    }
}
