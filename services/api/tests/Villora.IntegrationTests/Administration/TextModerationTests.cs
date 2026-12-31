using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Villora.Api.Administration;
using Villora.Api.Community;
using Villora.Api.Hosting;
using Villora.Api.Persistence;
using Villora.Modules.Administration.Domain;
using Villora.Modules.Audit.Domain;
using Villora.Modules.Community.Domain;
using Villora.Modules.Moderation;
namespace Villora.IntegrationTests.Administration;

public sealed partial class StaffTests
{
    private static readonly string[] ReportFields = ["body", "category", "createdAt", "hidden", "id", "parentId", "targetId"];
    private async Task<Guid> SubmitText(string path, object input)
    {
        using var response = await _client.PostAsJsonAsync(path, input, Ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ResourceReceipt>(Ct))!.Id;
    }
    [Fact]
    public async Task Text_moderation_private_paged_scope_freshness_and_atomic_audited_decisions()
    {
        var (villages, users, platform) = await SetupRoles();
        var village = villages["700001"];
        var other = villages["700002"];
        var staff = users[0].UserId;
        await Grant(village, staff, platform);
        Assert.True(await VillageOperator(staff, "bootstrap"));
        var cookie = await ConfirmVillage(staff, Bundle("village-bundle"), "v-code");
        var queue = $"{Workspace}/{village}/reports";
        var elsewhere = $"{Workspace}/{other}/reports";
        var route = $"/api/v1/villages/{village}/posts";
        _client.DefaultRequestHeaders.Authorization = new("Bearer", users[1].AccessKey);
        var post = await SubmitText(route, new CreateText(Guid.NewGuid(), "First post"));
        var replies = $"{route}/{post}/comments";
        var reply = await SubmitText(replies, new CreateText(Guid.NewGuid(), "First comment"));
        _client.DefaultRequestHeaders.Authorization = new("Bearer", users[2].AccessKey);
        var first = await SubmitText($"{route}/{post}/reports", new FileTextReport(Guid.NewGuid(), "spam"));
        var second = await SubmitText($"{replies}/{reply}/reports", new FileTextReport(Guid.NewGuid(), "unsafe"));
        _client.DefaultRequestHeaders.Authorization = new("Bearer", users[1].AccessKey);
        var third = await SubmitText($"{route}/{post}/reports", new FileTextReport(Guid.NewGuid(), "other"));
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, queue)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, queue, cookie: platform)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Get, elsewhere, cookie: cookie)).StatusCode);
        var page = (await (await Send(HttpMethod.Get, queue + "?limit=1", cookie: cookie)).Content.ReadFromJsonAsync<PagedResult<ReportItem>>(Ct))!;
        var rest = (await (await Send(HttpMethod.Get, queue + "?cursor=" + page.Page.NextCursor, cookie: cookie)).Content.ReadFromJsonAsync<PagedResult<ReportItem>>(Ct))!;
        Assert.Single(page.Items);
        Assert.Equal(2, rest.Items.Count);
        Assert.Equal(new[] { first, second, third }.Order(), page.Items.Concat(rest.Items).Select(x => x.Id).Order());
        using var rows = await Send(HttpMethod.Get, queue, cookie: cookie);
        var json = await rows.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.All(json.GetProperty("items").EnumerateArray(), x => Assert.Equal(ReportFields, x.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal)));
        Task<HttpResponseMessage> Resolve(string target, Guid id, string decision, bool csrf = true) => Send(HttpMethod.Post, $"{target}/{id}/resolution",
            JsonContent.Create(new ResolveTextReport(decision, "TEST-CASE-9")), cookie: cookie, csrfHeaders: csrf);
        Assert.Equal(HttpStatusCode.NotFound, (await Resolve(elsewhere, first, "remove")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Resolve(queue, first, "remove", false)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Resolve(queue, first, "unknown")).StatusCode);
        var authTime = _clock.Now;
        _clock.Now = _clock.Now.AddMinutes(5).AddSeconds(1);
        Assert.Equal(HttpStatusCode.Forbidden, (await Resolve(queue, first, "remove")).StatusCode);
        _clock.Now = authTime;
        var same = await Task.WhenAll(Resolve(queue, second, "remove"), Resolve(queue, second, "remove"));
        Assert.All(same, r => Assert.Equal(HttpStatusCode.NoContent, r.StatusCode));
        Assert.Equal(HttpStatusCode.Conflict, (await Resolve(queue, second, "dismiss")).StatusCode);
        Assert.Empty((await _client.GetFromJsonAsync<PagedResult<TextItem>>(replies, Ct))!.Items);
        Assert.Equal(HttpStatusCode.NoContent, (await Resolve(queue, first, "dismiss")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync($"{route}/{post}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Resolve(queue, third, "remove")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"{route}/{post}", Ct)).StatusCode);
        Assert.Empty((await _client.GetFromJsonAsync<PagedResult<TextItem>>(route, Ct))!.Items);
        Assert.Empty((await (await Send(HttpMethod.Get, queue, cookie: cookie)).Content.ReadFromJsonAsync<PagedResult<ReportItem>>(Ct))!.Items);
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VilloraDbContext>();
        var events = await db.Set<SecurityEvent>().Where(e => e.TargetType == "community-report").ToListAsync(Ct);
        Assert.Equal(3, events.Count);
        Assert.All(events, e =>
        {
            Assert.Equal(staff.ToString("N"), e.ActorId);
            Assert.Equal("TEST-CASE-9", e.Reason);
            Assert.StartsWith($"{village:N}/", e.TargetId, StringComparison.Ordinal);
            Assert.False(string.IsNullOrWhiteSpace(e.CorrelationId));
            Assert.NotEqual(default, e.OccurredAt);
        });
        Assert.Contains(events, e => e.TargetId == $"{village:N}/{second:N}/{reply:N}" && e.Action == "moderation.remove");
        var auditPage = (await (await Send(HttpMethod.Get, $"{Workspace}/{village}/audit", cookie: cookie)).Content.ReadFromJsonAsync<PagedResult<AuditEntry>>(Ct))!;
        Assert.Equal(3, auditPage.Items.Count(e => e.Kind.StartsWith("moderation.", StringComparison.Ordinal)));
    }
    [Theory]
    [InlineData("assignment")]
    [InlineData("lifecycle")]
    public async Task Text_moderation_waits_for_scope_changes_before_hiding_or_auditing(string revoke)
    {
        var (villages, users, platform) = await SetupRoles();
        var village = villages["700001"];
        await Grant(village, users[0].UserId, platform);
        Assert.True(await VillageOperator(users[0].UserId, "bootstrap"));
        var cookie = await ConfirmVillage(users[0].UserId, Bundle("village-bundle"), "v-code");
        _client.DefaultRequestHeaders.Authorization = new("Bearer", users[1].AccessKey);
        var route = $"/api/v1/villages/{village}/posts";
        var post = await SubmitText(route, new CreateText(Guid.NewGuid(), "Notice"));
        var report = await SubmitText($"{route}/{post}/reports", new FileTextReport(Guid.NewGuid(), "other"));
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VilloraDbContext>();
        await using var tx = await db.Database.BeginTransactionAsync(Ct);
        if (revoke == "assignment")
        {
            await db.Set<VillageAdmin>().Where(x => x.UserId == users[0].UserId).ExecuteDeleteAsync(Ct);
        }
        else
        {
            await scope.ServiceProvider.GetRequiredService<CommunityScope>().PinTransitionAsync(village, Ct);
            db.Add(new CommunityLifecycle { VillageId = village, State = CommunityLifecycle.Unpublished, Version = 1 });
            await db.SaveChangesAsync(Ct);
        }
        var queue = $"{Workspace}/{village}/reports";
        var pending = Send(HttpMethod.Post, $"{queue}/{report}/resolution", JsonContent.Create(new ResolveTextReport("remove", "TEST-9")), cookie: cookie);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        while (!await db.Database.SqlQueryRaw<bool>("""
            SELECT EXISTS (SELECT 1 FROM pg_locks WHERE NOT granted AND pg_backend_pid() = ANY(pg_blocking_pids(pid))) AS "Value"
            """).SingleAsync(timeout.Token))
        {
            await Task.Delay(10, timeout.Token);
        }
        await tx.CommitAsync(Ct);
        Assert.Equal(HttpStatusCode.NotFound, (await pending).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Get, queue, cookie: cookie)).StatusCode);
        Assert.Null((await db.Set<TextReport>().SingleAsync(Ct)).Decision);
        Assert.Null((await db.Set<CommunityText>().SingleAsync(Ct)).HiddenAt);
        Assert.False(await db.Set<SecurityEvent>().AnyAsync(e => e.TargetType == "community-report", Ct));
    }
}
