using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Villora.Api.Administration;
using Villora.Api.Community;
using Villora.Api.Hosting;
using Villora.Api.Identity;
using Villora.Api.Persistence;
using Villora.Modules.Administration.Domain;
using Villora.Modules.Community.Domain;
using Villora.Modules.Identity.Domain;
using Villora.Modules.Moderation;
namespace Villora.IntegrationTests.Community;

public sealed partial class VillageSelectionTests
{
    private static readonly string[] TextFields = ["body", "commentCount", "createdAt", "editedAt", "id", "isOwn", "reacted", "reactionCount"];
    private static async Task<Guid> Add(HttpClient client, string route, object input)
    {
        using var response = await client.PostAsJsonAsync(route, input, Ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ResourceReceipt>(Ct))!.Id;
    }
    private async Task<HttpClient> Resident(string subject, Guid village)
    {
        var keys = await LoginAsync(subject);
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", keys.AccessKey);
        await SelectAsync(client, village);
        return client;
    }
    [Fact]
    public async Task Text_participation_paging_replays_and_visibility_use_the_resource_not_preference()
    {
        var village = _villages["700001"];
        var other = _villages["700002"];
        var route = $"/api/v1/villages/{village}/posts";
        var elsewhere = $"/api/v1/villages/{other}/posts";
        using var a = await Resident("first", village);
        using var b = await Resident("second", other);
        Assert.Equal(HttpStatusCode.NotFound, (await b.GetAsync(route, Ct)).StatusCode);
        await SelectAsync(b, village);
        await SelectAsync(a, other);
        var input = new CreateText(Guid.NewGuid(), "గ్రామ సమాచారం");
        Assert.Equal(HttpStatusCode.BadRequest, (await a.PostAsJsonAsync(route, input with { Body = "Call ９９９９９ ９９９９９" }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await a.PostAsJsonAsync(route, input with { Body = "Write to resident@example.invalid" }, Ct)).StatusCode);
        var ids = await Task.WhenAll(Add(a, route, input), Add(a, route, input));
        var post = Assert.Single(ids.Distinct());
        var item = $"{route}/{post}";
        Assert.Equal(HttpStatusCode.Conflict, (await a.PostAsJsonAsync(route, input with { Body = "changed" }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await a.PostAsJsonAsync(elsewhere, input, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await a.PostAsJsonAsync(route, input with { RequestId = Guid.NewGuid() }, Ct)).StatusCode);
        var comments = item + "/comments";
        var firstComment = await Add(b, comments, new CreateText(Guid.NewGuid(), "First"));
        var secondComment = await Add(a, comments, new CreateText(Guid.NewGuid(), "Second"));
        var newest = await Add(b, route, new CreateText(Guid.NewGuid(), "Other post"));
        var page = (await a.GetFromJsonAsync<PagedResult<TextItem>>(route + "?limit=1", Ct))!;
        Assert.Equal(newest, Assert.Single(page.Items).Id);
        Assert.False(page.Items[0].IsOwn);
        Assert.Equal(post, Assert.Single((await a.GetFromJsonAsync<PagedResult<TextItem>>(route + "?cursor=" + page.Page.NextCursor, Ct))!.Items).Id);
        foreach (var invalid in new[] { comments + "?cursor=" + page.Page.NextCursor, elsewhere + "?cursor=" + page.Page.NextCursor, route + "?limit=51", route + "?cursor=invalid" })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await a.GetAsync(invalid, Ct)).StatusCode);
        }
        var replies = (await a.GetFromJsonAsync<PagedResult<TextItem>>(comments + "?limit=1", Ct))!;
        Assert.Equal(secondComment, Assert.Single(replies.Items).Id);
        Assert.Equal(firstComment, Assert.Single((await a.GetFromJsonAsync<PagedResult<TextItem>>(comments + "?cursor=" + replies.Page.NextCursor, Ct))!.Items).Id);
        Assert.Equal(HttpStatusCode.NotFound, (await b.DeleteAsync(item, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await a.PutAsJsonAsync($"{comments}/{firstComment}", new EditText("no"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await a.GetAsync($"{elsewhere}/{post}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await a.PutAsJsonAsync(item, new EditText("Updated"), Ct)).StatusCode);
        Assert.Equal(post, await Add(a, route, input)); // original creation retry remains valid after edit
        var reaction = item + "/reaction";
        foreach (var response in await Task.WhenAll(b.PutAsync(reaction, null, Ct), b.PutAsync(reaction, null, Ct)))
        {
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }
        var view = (await b.GetFromJsonAsync<TextItem>(item, Ct))!;
        Assert.True(view.Reacted);
        Assert.False(view.IsOwn);
        Assert.Equal(1, view.ReactionCount);
        Assert.Equal(2, view.CommentCount);
        Assert.NotNull(view.EditedAt);
        Assert.True(view.EditedAt >= view.CreatedAt);
        Assert.Equal("Updated", view.Body);
        var json = await b.GetFromJsonAsync<JsonElement>(item, Ct);
        Assert.Equal(TextFields, json.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal(HttpStatusCode.NoContent, (await b.DeleteAsync(reaction, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await b.DeleteAsync(reaction, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await b.DeleteAsync($"{comments}/{firstComment}", Ct)).StatusCode);
        Assert.Equal(1, (await a.GetFromJsonAsync<TextItem>(item, Ct))!.CommentCount);
        Assert.Equal(HttpStatusCode.NoContent, (await a.DeleteAsync(item, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await b.GetAsync(comments, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await b.PostAsJsonAsync(comments, input, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await b.PostAsJsonAsync($"{comments}/{secondComment}/reports", new FileTextReport(Guid.NewGuid(), "other"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await a.PostAsJsonAsync(route, input, Ct)).StatusCode);
    }
    [Fact]
    public async Task Text_participation_rejects_spoofed_fields_invalid_text_csrf_and_exhausted_budget()
    {
        var village = _villages["700001"];
        var route = $"/api/v1/villages/{village}/posts";
        var input = new CreateText(Guid.NewGuid(), "Example");
        using var anon = _factory.CreateClient(new() { HandleCookies = false, BaseAddress = new("https://localhost") });
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync(route, Ct)).StatusCode);
        using var client = await Resident("first", village);
        foreach (var invalid in new object[] { new { input.RequestId, input.Body, ownerId = Guid.NewGuid() }, new { input.RequestId, input.Body, media = "x" },
                 new CreateText(Guid.Empty, "ok"), input with { Body = " \n " }, input with { Body = new string('x', 2001) }, input with { Body = "a\0b" } })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(route, invalid, Ct)).StatusCode);
        }
        var keys = await LoginAsync("first", SessionChannel.Web);
        anon.DefaultRequestHeaders.Add("Cookie", SessionCookies.Access + "=" + keys.AccessKey);
        Assert.Equal(HttpStatusCode.Forbidden, (await anon.PostAsJsonAsync(route, input, Ct)).StatusCode);
        var post = await Add(client, route, input);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync($"{route}/{post}/reaction", new { userId = Guid.NewGuid() }, Ct)).StatusCode);
        var reports = $"{route}/{post}/reports";
        var report = new FileTextReport(Guid.NewGuid(), "spam");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(reports, report with { Category = "arbitrary" }, Ct)).StatusCode);
        var id = await Add(client, reports, report);
        Assert.Equal(id, await Add(client, reports, report));
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(reports, report with { Category = "other" }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(reports, report with { RequestId = Guid.NewGuid() }, Ct)).StatusCode);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VilloraDbContext>();
        Assert.Equal(2, (await db.Set<ParticipationWindow>().AsNoTracking().SingleAsync(Ct)).Used);
        await db.Set<ParticipationWindow>().ExecuteUpdateAsync(s => s.SetProperty(w => w.Used, 59), Ct);
        var race = await Task.WhenAll(client.PostAsJsonAsync(route, new CreateText(Guid.NewGuid(), "X"), Ct), client.PostAsJsonAsync(route, new CreateText(Guid.NewGuid(), "Y"), Ct));
        Assert.Single(race, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Single(race, r => r.StatusCode == HttpStatusCode.TooManyRequests);
        Assert.Equal(post, await Add(client, route, input));
        Assert.Equal(2, await db.Set<CommunityText>().CountAsync(Ct));
    }
    [Theory]
    [InlineData("session", HttpStatusCode.Unauthorized)]
    [InlineData("account", HttpStatusCode.Unauthorized)]
    [InlineData("relationship", HttpStatusCode.NotFound)]
    [InlineData("lifecycle", HttpStatusCode.NotFound)]
    public async Task Text_write_waiting_for_revocation_rechecks_after_lock(string revoke, HttpStatusCode expected)
    {
        var village = _villages["700001"];
        using var client = await Resident("first", village);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VilloraDbContext>();
        await using var tx = await db.Database.BeginTransactionAsync(Ct);
        switch (revoke)
        {
            case "session": await db.Set<Session>().ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, DateTimeOffset.UtcNow), Ct); break;
            case "account": await db.Set<User>().ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, UserStatus.Disabled), Ct); break;
            case "relationship": await db.Set<ResidentRelationship>().ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, DateTimeOffset.UtcNow), Ct); break;
            default:
                await scope.ServiceProvider.GetRequiredService<CommunityScope>().PinTransitionAsync(village, Ct);
                db.Add(new CommunityLifecycle { VillageId = village, State = CommunityLifecycle.Unpublished, Version = 1 });
                await db.SaveChangesAsync(Ct);
                break;
        }
        var route = $"/api/v1/villages/{village}/posts";
        var pending = client.PostAsJsonAsync(route, new CreateText(Guid.NewGuid(), "Waiting"), Ct);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        while (!await db.Database.SqlQueryRaw<bool>("""
            SELECT EXISTS (SELECT 1 FROM pg_locks WHERE NOT granted AND pg_backend_pid() = ANY(pg_blocking_pids(pid))) AS "Value"
            """).SingleAsync(timeout.Token))
        {
            await Task.Delay(10, timeout.Token);
        }
        await tx.CommitAsync(Ct);
        Assert.Equal(expected, (await pending).StatusCode);
        Assert.Equal(expected, (await client.GetAsync(route, Ct)).StatusCode);
        Assert.False(await db.Set<CommunityText>().AnyAsync(Ct));
        Assert.False(await db.Set<ParticipationWindow>().AnyAsync(Ct));
    }
    [Fact]
    public async Task Text_migration_upgrades_lifecycle_baseline_preserving_identity()
    {
        var cs = await _postgres!.CreateDatabaseAsync(Ct);
        await using var db = new VilloraDbContext(new DbContextOptionsBuilder<VilloraDbContext>().UseNpgsql(cs).Options);
        await db.GetService<IMigrator>().MigrateAsync("20261231222505_CommunityLifecycle", Ct);
        var user = new User { Id = Guid.NewGuid(), DisplayName = "Prior", CreatedAt = DateTimeOffset.UtcNow, Status = UserStatus.Active };
        db.Add(user);
        await db.SaveChangesAsync(Ct);
        await db.Database.MigrateAsync(Ct);
        Assert.Equal(user.Id, (await db.Set<User>().AsNoTracking().SingleAsync(Ct)).Id);
        Assert.Empty(await db.Set<CommunityText>().ToListAsync(Ct));
        Assert.Empty(await db.Set<TextReport>().ToListAsync(Ct));
        Assert.Empty(await db.Database.GetPendingMigrationsAsync(Ct));
    }
}
