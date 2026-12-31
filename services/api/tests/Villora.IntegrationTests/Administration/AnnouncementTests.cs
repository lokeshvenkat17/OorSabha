using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Villora.Api.Administration;
using Villora.Api.Announcements;
using Villora.Api.Hosting;
using Villora.Api.Persistence;
using Villora.Modules.Administration.Domain;
using Villora.Modules.Announcements;
using Villora.Modules.Audit.Domain;
using Villora.Modules.Identity.Domain;
namespace Villora.IntegrationTests.Administration;

public sealed partial class StaffTests
{
    private static readonly string[] PublishedAnnouncementFields = ["fields", "id", "publishedAt", "source", "status"];
    private async Task<(Guid Village, Guid Elsewhere, string Staff, string Platform, string Author, string ReviewerResident)> NoticeActors()
    {
        var (villages, users, platform) = await SetupRoles();
        var village = villages["700001"];
        await Grant(village, users[0].UserId, platform);
        Assert.True(await VillageOperator(users[0].UserId, "bootstrap"));
        var staff = await ConfirmVillage(users[0].UserId, Bundle("village-bundle"), "v-code");
        return (village, villages["700002"], staff, platform, users[1].AccessKey, users[0].AccessKey);
    }
    private static async Task<T> ReadNotice<T>(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }
    [Fact]
    public async Task Announcement_lifecycle_separates_review_and_release_and_confines_private_data()
    {
        var a = await NoticeActors();
        var root = $"/api/v1/villages/{a.Village}/announcements";
        var queue = $"{Workspace}/{a.Village}/announcements";
        var start = _clock.Now.AddMinutes(1);
        var end = start.AddMinutes(1);
        var f = new NoticeFields("te", "గ్రామ సమాచారం", "Meeting at the hall", start, end);
        var input = new CreateNotice(Guid.NewGuid(), f);
        Task<HttpResponseMessage> Own(string route, int version) => _client.PostAsJsonAsync(root + route, new NoticeVersion(version), Ct);
        Task<HttpResponseMessage> Decision(Guid id, string action, int version, string reason = "TEST-4", bool csrf = true) => Send(HttpMethod.Post, $"{queue}/{id}/{action}", JsonContent.Create(new NoticeDecision(version, reason)), cookie: a.Staff, csrfHeaders: csrf);
        Task<PagedResult<ReleasedItem>?> Public() => _client.GetFromJsonAsync<PagedResult<ReleasedItem>>(root, Ct);
        async Task<int> Count() => (await ReadNotice<QueueCount>(await Send(HttpMethod.Get, queue + "/count", cookie: a.Staff))).Count;
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.PostAsJsonAsync(root, input, Ct)).StatusCode);
        _client.DefaultRequestHeaders.Authorization = new("Bearer", a.Author);
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsJsonAsync(root, new { input.RequestId, input.Fields, status = "published" }, Ct)).StatusCode);
        var draft = await ReadNotice<NoticeReceipt>(await _client.PostAsJsonAsync(root, input, Ct));
        Assert.Equal(draft, await ReadNotice<NoticeReceipt>(await _client.PostAsJsonAsync(root, input, Ct)));
        Assert.Equal(HttpStatusCode.Conflict, (await _client.PostAsJsonAsync(root, input with { Fields = f with { Body = "Changed" } }, Ct)).StatusCode);
        var id = draft.Id;
        var detailUrl = $"{root}?noticeId={id}";
        Assert.Empty((await _client.GetFromJsonAsync<PagedResult<ReleasedItem>>(detailUrl, Ct))!.Items);
        Assert.Equal(0, await Count());
        Assert.Empty((await Public())!.Items);
        _client.DefaultRequestHeaders.Authorization = new("Bearer", a.ReviewerResident);
        Assert.Empty((await _client.GetFromJsonAsync<PagedResult<SubmissionItem>>(root + "/mine", Ct))!.Items);
        Assert.Equal(HttpStatusCode.NotFound, (await Own($"/{id}/submit", 1)).StatusCode);
        var self = await ReadNotice<NoticeReceipt>(await _client.PostAsJsonAsync(root, input, Ct));
        (await Own($"/{self.Id}/submit", 1)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await Decision(self.Id, "approve", 2)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Decision(self.Id, "publish", 2)).StatusCode);
        (await Own($"/{self.Id}/cancel", 2)).EnsureSuccessStatusCode();
        _client.DefaultRequestHeaders.Authorization = new("Bearer", a.Author);
        (await Own($"/{id}/submit", 1)).EnsureSuccessStatusCode();
        Assert.Equal(1, await Count());
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, queue, cookie: a.Platform)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Get, $"{Workspace}/{a.Elsewhere}/announcements/count", cookie: a.Staff)).StatusCode);
        Assert.Equal(id, Assert.Single((await ReadNotice<PagedResult<SubmissionItem>>(await Send(HttpMethod.Get, queue, cookie: a.Staff))).Items).Id);
        Assert.Equal(HttpStatusCode.Conflict, (await Decision(id, "publish", 2)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Decision(id, "reject", 2, "unclear", false)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Decision(id, "reject", 2, "")).StatusCode);
        _clock.Now = _clock.Now.AddMinutes(6);
        Assert.Equal(HttpStatusCode.Forbidden, (await Decision(id, "approve", 2)).StatusCode);
        _clock.Now = _clock.Now.AddMinutes(-6);
        (await Decision(id, "reject", 2, "unclear")).EnsureSuccessStatusCode();
        var mine = Assert.Single((await _client.GetFromJsonAsync<PagedResult<SubmissionItem>>(root + "/mine", Ct))!.Items);
        Assert.Equal("unclear", mine.RejectionReason);
        Assert.Equal(HttpStatusCode.Conflict, (await _client.PutAsJsonAsync($"{root}/{id}", new EditNotice(2, f), Ct)).StatusCode);
        (await _client.PutAsJsonAsync($"{root}/{id}", new EditNotice(3, f), Ct)).EnsureSuccessStatusCode();
        (await Own($"/{id}/submit", 4)).EnsureSuccessStatusCode();
        var race = await Task.WhenAll(Decision(id, "approve", 5), Decision(id, "approve", 5));
        Assert.Single(race, r => r.IsSuccessStatusCode);
        Assert.Single(race, r => r.StatusCode == HttpStatusCode.Conflict);
        Assert.Empty((await Public())!.Items);
        (await Decision(id, "publish", 6)).EnsureSuccessStatusCode();
        Assert.Equal(0, await Count());
        Assert.Empty((await Public())!.Items);
        Assert.Equal(HttpStatusCode.Conflict, (await _client.PutAsJsonAsync($"{root}/{id}", new EditNotice(7, f), Ct)).StatusCode);
        _client.DefaultRequestHeaders.Authorization = null;
        _clock.Now = start;
        Assert.Equal(id, Assert.Single((await _client.GetFromJsonAsync<PagedResult<ReleasedItem>>(detailUrl, Ct))!.Items).Id);
        var visible = Assert.Single((await Public())!.Items);
        Assert.Equal((id, "published", "resident-submission"), (visible.Id, visible.Status, visible.Source));
        var json = await _client.GetFromJsonAsync<JsonElement>(root, Ct);
        Assert.Equal(PublishedAnnouncementFields, json.GetProperty("items")[0].EnumerateObject().Select(x => x.Name).Order(StringComparer.Ordinal));
        _clock.Now = end;
        Assert.Empty((await Public())!.Items);
        _clock.Now = start;
        (await Decision(id, "archive", 7)).EnsureSuccessStatusCode();
        Assert.Empty((await Public())!.Items);
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VilloraDbContext>();
        var events = await db.Set<SecurityEvent>().Where(x => x.TargetType == "announcement").ToListAsync(Ct);
        Assert.Equal(4, events.Count);
        Assert.All(events, e => { Assert.Equal($"{a.Village:N}/{id:N}", e.TargetId); Assert.False(string.IsNullOrEmpty(e.CorrelationId)); Assert.NotNull(e.ActorId); });
        Assert.Single(await db.Set<AnnouncementRelease>().ToListAsync(Ct));
    }
    [Fact]
    public async Task Announcement_pages_bind_cursor_and_filter_before_limiting()
    {
        var a = await NoticeActors();
        _client.DefaultRequestHeaders.Authorization = new("Bearer", a.Author);
        var root = $"/api/v1/villages/{a.Village}/announcements";
        var queue = $"{Workspace}/{a.Village}/announcements";
        List<Guid> released = [];
        foreach (var title in new[] { "Hall", "Library", "Draft" })
        {
            var notice = await ReadNotice<NoticeReceipt>(await _client.PostAsJsonAsync(root, new CreateNotice(Guid.NewGuid(), new("en", title, "Open on Monday", null, null)), Ct));
            if (title == "Draft")
            {
                continue;
            }
            released.Add(notice.Id);
            (await _client.PostAsJsonAsync($"{root}/{notice.Id}/submit", new NoticeVersion(1), Ct)).EnsureSuccessStatusCode();
            (await Send(HttpMethod.Post, $"{queue}/{notice.Id}/approve", JsonContent.Create(new NoticeDecision(2, "checked")), cookie: a.Staff)).EnsureSuccessStatusCode();
            (await Send(HttpMethod.Post, $"{queue}/{notice.Id}/publish", JsonContent.Create(new NoticeDecision(3, "release")), cookie: a.Staff)).EnsureSuccessStatusCode();
        }
        var first = await ReadNotice<PagedResult<ReleasedItem>>(await _client.GetAsync(root + "?limit=1", Ct));
        Assert.True(first.Page.HasMore);
        var cursor = first.Page.NextCursor;
        var next = await ReadNotice<PagedResult<ReleasedItem>>(await _client.GetAsync(root + "?limit=1&cursor=" + cursor, Ct));
        Assert.False(next.Page.HasMore);
        Assert.Equal(released.Order(), first.Items.Concat(next.Items).Select(x => x.Id).Order());
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.GetAsync(root + "/mine?cursor=" + cursor, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.GetAsync($"/api/v1/villages/{a.Elsewhere}/announcements?cursor={cursor}", Ct)).StatusCode);
    }
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Announcement_decision_serializes_with_scope_revocation(bool suspend)
    {
        var a = await NoticeActors();
        _client.DefaultRequestHeaders.Authorization = new("Bearer", a.Author);
        var root = $"/api/v1/villages/{a.Village}/announcements";
        var id = (await ReadNotice<NoticeReceipt>(await _client.PostAsJsonAsync(root, new CreateNotice(Guid.NewGuid(), new("en", "Hall", "Meeting", null, null)), Ct))).Id;
        (await _client.PostAsJsonAsync($"{root}/{id}/submit", new NoticeVersion(1), Ct)).EnsureSuccessStatusCode();
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VilloraDbContext>();
        await using var tx = await db.Database.BeginTransactionAsync(Ct);
        if (suspend)
        {
            await scope.ServiceProvider.GetRequiredService<CommunityScope>().PinTransitionAsync(a.Village, Ct);
            db.Add(new CommunityLifecycle { VillageId = a.Village, State = CommunityLifecycle.Suspended, Version = 1 });
            await db.SaveChangesAsync(Ct);
        }
        else
        {
            await db.Set<VillageAdmin>().Where(x => x.VillageId == a.Village).ExecuteDeleteAsync(Ct);
        }
        var pending = Send(HttpMethod.Post, $"{Workspace}/{a.Village}/announcements/{id}/approve", JsonContent.Create(new NoticeDecision(2, "TEST-4")), cookie: a.Staff);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        while (!await db.Database.SqlQueryRaw<bool>("SELECT EXISTS (SELECT 1 FROM pg_locks WHERE NOT granted AND pg_backend_pid() = ANY(pg_blocking_pids(pid))) AS \"Value\"").SingleAsync(timeout.Token))
        {
            await Task.Delay(10, timeout.Token);
        }
        await tx.CommitAsync(Ct);
        Assert.Equal(HttpStatusCode.NotFound, (await pending).StatusCode);
        Assert.Equal("submitted", (await db.Set<Announcement>().SingleAsync(Ct)).Status);
        Assert.False(await db.Set<SecurityEvent>().AnyAsync(x => x.TargetType == "announcement", Ct));
        if (suspend)
        {
            Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync(root, Ct)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync(root + "/mine", Ct)).StatusCode);
        }
    }
    [Fact]
    public async Task Announcement_upgrade_preserves_prior_account_and_creates_empty_tables()
    {
        var connection = await _pg!.CreateDatabaseAsync(Ct);
        using var db = new VilloraDbContext(new DbContextOptionsBuilder<VilloraDbContext>().UseNpgsql(connection).Options);
        await db.GetService<IMigrator>().MigrateAsync("20261231231042_CommunityTextEditTime", Ct);
        var id = Guid.NewGuid();
        db.Add(new User { Id = id, DisplayName = "Prior", Status = UserStatus.Active, CreatedAt = _clock.Now });
        await db.SaveChangesAsync(Ct);
        await db.Database.MigrateAsync(Ct);
        Assert.Equal(id, (await db.Set<User>().AsNoTracking().SingleAsync(Ct)).Id);
        Assert.Empty(await db.Set<Announcement>().ToListAsync(Ct));
        Assert.Empty(await db.Set<AnnouncementRelease>().ToListAsync(Ct));
        Assert.Empty(await db.Database.GetPendingMigrationsAsync(Ct));
    }
}
