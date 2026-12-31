using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Villora.Api.Administration;
using Villora.Api.Hosting;
using Villora.Api.Persistence;
using Villora.Modules.Administration.Domain;
using Villora.Modules.Audit.Domain;
using Villora.Modules.Community.Domain;
using Villora.Modules.Geography.Domain;
using Villora.Modules.Geography.Import;
using Villora.Modules.Identity.Application;
using Villora.Modules.Identity.Domain;
using Villora.Tests.Fixtures;
namespace Villora.IntegrationTests.Administration;

public sealed partial class StaffTests
{
    private static string Admins(Guid village) => $"{Admin}/villages/{village}/admins";
    private async Task<(Dictionary<string, Guid> Villages, List<IssuedKeys> Users, string Cookie)> SetupRoles()
    {
        Assert.True(await Operator("bootstrap"));
        var bundle = Bundle();
        await Confirm(bundle, "code");
        _clock.Now = DateTimeOffset.FromUnixTimeSeconds(_clock.Now.AddMinutes(1).ToUnixTimeSeconds());
        using var login = await Login(bundle);
        var cookie = login.Headers.GetValues("Set-Cookie").Single().Split(';')[0];
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VilloraDbContext>();
        using var lgd = new SyntheticLgd();
        var snapshot = LgdSnapshotBuilder.Build(lgd.Write(), SyntheticLgd.StateCode);
        await ReferencePromoter.PromoteAsync(db, snapshot, new(null, snapshot.Fingerprint, "test", "test", "corr"), _clock, false, Ct);
        var villages = await db.Set<RevenueVillage>().ToDictionaryAsync(v => v.LgdCode, v => v.Id, Ct);
        List<IssuedKeys> users = [];
        foreach (var name in new[] { "Test Alpha", "Test Beta", "Test Delta", "Test Elsewhere" })
        {
            db.Add(new Enrollment { Id = Guid.NewGuid(), Issuer = "test", Subject = name, DisplayName = name, CreatedAt = _clock.Now });
            await db.SaveChangesAsync(Ct);
            var session = await scope.ServiceProvider.GetRequiredService<SessionService>().StartAsync(db, "test", name, _clock.Now, SessionChannel.Native, "corr", Ct);
            users.Add(session.Keys!);
            db.Add(new ResidentRelationship { UserId = session.Keys!.UserId, VillageId = villages[name == "Test Elsewhere" ? "700002" : "700001"] });
            await db.SaveChangesAsync(Ct);
        }
        return (villages, users, cookie);
    }
    private Task<HttpResponseMessage> Change(string route, string cookie, string? etag, Guid key, Guid? added, Guid? removed = null) =>
        Send(HttpMethod.Post, route + "/changes", JsonContent.Create(new ChangeRequest(added, removed, "TEST-123")), cookie: cookie, etag: etag, requestId: key);
    private async Task<string> Etag(string route, string cookie) => (await Send(HttpMethod.Get, route, cookie: cookie)).Headers.ETag!.Tag;
    [Fact]
    public async Task Writer_waiting_on_operator_revocation_rechecks_cookie_after_lock()
    {
        var (villages, users, cookie) = await SetupRoles();
        var route = Admins(villages["700001"]);
        var etag = await Etag(route, cookie);
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VilloraDbContext>();
        await using var tx = await db.Database.BeginTransactionAsync(Ct);
        await db.Set<PlatformStaff>().ExecuteUpdateAsync(s => s.SetProperty(a => a.Revoked, true), Ct);
        // Reader sees the old committed session; its subsequent FOR UPDATE must wait for this transaction.
        var pending = Change(route, cookie, etag, Guid.NewGuid(), users[0].UserId);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        while (!await db.Database.SqlQueryRaw<bool>("""
            SELECT EXISTS (SELECT 1 FROM pg_locks WHERE NOT granted
                AND pg_backend_pid() = ANY(pg_blocking_pids(pid))) AS "Value"
            """).SingleAsync(timeout.Token))
        {
            await Task.Delay(10, timeout.Token);
        }
        await tx.CommitAsync(Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, (await pending).StatusCode);
        Assert.Empty(await db.Set<VillageAdmin>().ToListAsync(Ct));
        Assert.Empty(await db.Set<VillageAdminChange>().ToListAsync(Ct));
    }
    [Fact]
    public async Task Competing_grants_replay_replace_and_revoke_keep_version_history_and_audit_atomic()
    {
        var (villages, users, cookie) = await SetupRoles();
        var village = villages["700001"];
        var route = Admins(village);
        var initial = await Etag(route, cookie);
        var keys = new[] { Guid.NewGuid(), Guid.NewGuid() };
        var race = await Task.WhenAll(Change(route, cookie, initial, keys[0], users[0].UserId), Change(route, cookie, initial, keys[1], users[1].UserId));
        var winner = Array.IndexOf(race, Assert.Single(race, r => r.StatusCode == HttpStatusCode.OK));
        Assert.Single(race, r => r.StatusCode == HttpStatusCode.PreconditionFailed);
        var first = users[winner].UserId;
        var second = users[1 - winner].UserId;
        Assert.Equal(HttpStatusCode.Conflict, (await Change(route, cookie, initial, keys[winner], second)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Change(route, cookie, await Etag(route, cookie), Guid.NewGuid(), second)).StatusCode);
        var replay = await Change(route, cookie, initial, keys[winner], first);
        Assert.Equal(await race[winner].Content.ReadAsStringAsync(Ct), await replay.Content.ReadAsStringAsync(Ct));
        var version2 = await Etag(route, cookie);
        Assert.Equal(HttpStatusCode.Conflict, (await Change(route, cookie, version2, Guid.NewGuid(), second, first)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Change(route, cookie, version2, Guid.NewGuid(), users[2].UserId, first)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Change(route, cookie, await Etag(route, cookie), Guid.NewGuid(), null, second)).StatusCode);
        var list = await (await Send(HttpMethod.Get, route, cookie: cookie)).Content.ReadFromJsonAsync<PagedResult<VillageAdminUser>>(Ct);
        Assert.Equal(users[2].UserId, Assert.Single(list!.Items).UserId);
        var history = await (await Send(HttpMethod.Get, route + "/history?limit=2", cookie: cookie)).Content.ReadFromJsonAsync<PagedResult<AssignmentChange>>(Ct);
        Assert.Equal([4L, 3L], history!.Items.Select(x => x.Version));
        Assert.Equal(first, history.Items[1].Removed);
        Assert.Equal(users[2].UserId, history.Items[1].Added);
        var query = "/history?cursor=" + history.Page.NextCursor;
        var rest = await (await Send(HttpMethod.Get, route + query, cookie: cookie)).Content.ReadFromJsonAsync<PagedResult<AssignmentChange>>(Ct);
        Assert.Equal([2L, 1L], rest!.Items.Select(x => x.Version));
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Get, Admins(villages["700002"]) + query, cookie: cookie)).StatusCode);
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VilloraDbContext>();
        Assert.Equal(4, await db.Set<VillageAdminChange>().CountAsync(Ct));
        Assert.Equal(4, await db.Set<SecurityEvent>().CountAsync(e => e.Action.StartsWith("village-admin.") && e.ActorId == "named-admin" && e.Reason == "TEST-123", Ct));
        _client.DefaultRequestHeaders.Authorization = new("Bearer", users[2].AccessKey);
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync("/api/v1/me", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, route + "/history")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Change(route, "", version2, Guid.NewGuid(), first)).StatusCode);
    }
    [Fact]
    public async Task Scope_eligibility_csrf_step_up_and_live_platform_revocation_apply_to_management()
    {
        var (villages, users, cookie) = await SetupRoles();
        var route = Admins(villages["700001"]);
        var etag = await Etag(route, cookie);
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VilloraDbContext>();
        await db.Set<ResidentRelationship>().Where(r => r.UserId == users[1].UserId).ExecuteUpdateAsync(s => s.SetProperty(r => r.RevokedAt, _clock.Now), Ct);
        await db.Set<User>().Where(u => u.Id == users[2].UserId).ExecuteUpdateAsync(s => s.SetProperty(u => u.Status, UserStatus.Disabled), Ct);
        var eligible = await (await Send(HttpMethod.Get, route + "/eligible?q=Test", cookie: cookie)).Content.ReadFromJsonAsync<VillageAdminUser[]>(Ct);
        Assert.Equal(users[0].UserId, Assert.Single(eligible!).UserId);
        foreach (var code in new[] { "700003", "700004" }) // inactive; active but unpublished
        {
            Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Get, Admins(villages[code]) + "/eligible?q=Test", cookie: cookie)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await Change(Admins(villages[code]), cookie, etag, Guid.NewGuid(), users[0].UserId)).StatusCode);
        }
        foreach (var user in users.Skip(1))
        {
            Assert.Equal(HttpStatusCode.NotFound, (await Change(route, cookie, etag, Guid.NewGuid(), user.UserId)).StatusCode);
        }
        var key = Guid.NewGuid();
        var input = new ChangeRequest(users[0].UserId, null, "TEST-123");
        foreach (var (origin, header, csrf) in new[] { (Origin, "1", false), ("https://other.invalid", "1", true), (Origin, (string?)null, true) })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Post, route + "/changes", JsonContent.Create(input), origin, header, cookie, etag, key, csrf)).StatusCode);
        }
        Assert.Equal(HttpStatusCode.PreconditionRequired, (await Change(route, cookie, null, key, users[0].UserId)).StatusCode);
        _clock.Now = _clock.Now.AddMinutes(5);
        Assert.Equal(HttpStatusCode.OK, (await Change(route, cookie, etag, key, users[0].UserId)).StatusCode);
        _clock.Now = _clock.Now.AddSeconds(1);
        Assert.Equal(HttpStatusCode.Forbidden, (await Change(route, cookie, etag, key, users[0].UserId)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Get, route, cookie: cookie)).StatusCode);
        Assert.True(await Operator("revoke"));
        Assert.Equal(HttpStatusCode.Unauthorized, (await Change(route, cookie, etag, key, users[0].UserId)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, route + "/history", cookie: cookie)).StatusCode);
        Assert.Equal(1, await db.Set<VillageAdminChange>().CountAsync(Ct));
    }
}
