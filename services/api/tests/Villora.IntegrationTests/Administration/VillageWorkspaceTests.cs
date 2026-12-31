using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using OtpNet;
using Villora.Api.Administration;
using Villora.Api.Persistence;
using Villora.Modules.Administration.Domain;
using Villora.Modules.Audit.Domain;
using Villora.Modules.Community.Application;
using Villora.Modules.Community.Domain;
using Villora.Modules.Geography.Domain;
using Villora.Modules.Identity.Domain;
namespace Villora.IntegrationTests.Administration;

public sealed partial class StaffTests
{
    private const string Workspace = Admin + "/workspace/villages";
    private const string VillageName = "named-village";
    private async Task<bool> VillageOperator(Guid user, string action, string file = "village-bundle")
    {
        using var scope = _app.Services.CreateScope();
        return await StaffCommand.ExecuteAsync(scope.ServiceProvider, [action, VillageName, "named-operator", "TEST-2", Path.Combine(_dir, file)], Ct, user);
    }
    private Task<HttpResponseMessage> VillageLogin(string[] factors, bool valid = true) => Send(HttpMethod.Post, Admin + "/workspace/login",
        JsonContent.Create(new { name = VillageName, password = valid ? factors[0] : "wrong", code = Code(factors) }));
    private async Task Grant(Guid village, Guid user, string platform)
    {
        var route = Admins(village);
        Assert.Equal(HttpStatusCode.OK, (await Change(route, platform, await Etag(route, platform), Guid.NewGuid(), user)).StatusCode);
    }
    private async Task<string> ConfirmVillage(Guid user, string[] factors, string file)
    {
        StaffSecrets.WriteNew(Path.Combine(_dir, file), Code(factors));
        Assert.True(await VillageOperator(user, "confirm", file));
        Assert.Equal(HttpStatusCode.Unauthorized, (await VillageLogin(factors)).StatusCode);
        _clock.Now = _clock.Now.AddMinutes(1);
        var logins = await Task.WhenAll(VillageLogin(factors), VillageLogin(factors));
        Assert.Single(logins, r => r.StatusCode == HttpStatusCode.Unauthorized);
        return Assert.Single(logins, r => r.StatusCode == HttpStatusCode.NoContent).Headers.GetValues("Set-Cookie").Single().Split(';')[0];
    }
    private Task<HttpResponseMessage> Put(string route, string cookie, string? etag, bool csrf = true) => Send(HttpMethod.Put, route,
        JsonContent.Create(new DescriptionUpdate("గ్రామ సమాచారం", "UPDATE-12")), cookie: cookie, etag: etag, csrfHeaders: csrf);
    [Fact]
    public async Task Named_factors_require_current_grant_and_recovery_or_revoke_ends_session()
    {
        var (villages, users, platform) = await SetupRoles();
        var id = users[0].UserId;
        Assert.False(await VillageOperator(id, "bootstrap"));
        await Grant(villages["700001"], id, platform);
        Assert.True(await VillageOperator(id, "bootstrap"));
        var factors = Bundle("village-bundle");
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VilloraDbContext>();
        var stored = await db.Set<VillageStaff>().AsNoTracking().SingleAsync(Ct);
        Assert.True(stored.UserId == id && stored.PasswordHash != factors[0] && !stored.WrappedSeed.SequenceEqual(Base32Encoding.ToBytes(factors[1])));
        Assert.Equal(HttpStatusCode.Unauthorized, (await VillageLogin(factors)).StatusCode);
        var cookie = await ConfirmVillage(id, factors, "village-code");
        Assert.Equal("VillageAdmin", (await (await Send(HttpMethod.Get, Admin + "/me", cookie: cookie)).Content.ReadFromJsonAsync<StaffMe>(Ct))!.Role);
        _clock.Now = _clock.Now.AddMinutes(5);
        for (var i = 0; i < 6; i++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await VillageLogin(factors, false)).StatusCode);
        }
        Assert.Equal(HttpStatusCode.Unauthorized, (await VillageLogin(factors)).StatusCode);
        Assert.True(await VillageOperator(id, "recover", "replacement"));
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, Workspace, cookie: cookie)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await VillageLogin(factors)).StatusCode);
        cookie = await ConfirmVillage(id, Bundle("replacement"), "replacement-code");
        Assert.True(await VillageOperator(id, "revoke"));
        Assert.False(await VillageOperator(id, "recover", "forbidden"));
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, Workspace, cookie: cookie)).StatusCode);
        Assert.True(await db.Set<VillageStaff>().AnyAsync(s => s.Revoked && s.PasswordHash == "" && s.WrappedSeed.Length == 0 && s.SessionDigest == null, Ct));
    }
    [Fact]
    public async Task Workspace_isolated_from_platform_and_resident_and_public_view_is_versioned()
    {
        var (villages, users, platform) = await SetupRoles();
        var id = users[0].UserId;
        var first = villages["700001"];
        var other = villages["700002"];
        var publicRoute = $"/api/v1/villages/{first}/description";
        var read = $"{Workspace}/{first}/description";
        var elsewhere = $"{Workspace}/{other}/description";
        await Grant(first, id, platform);
        Assert.True(await VillageOperator(id, "bootstrap"));
        var cookie = await ConfirmVillage(id, Bundle("village-bundle"), "v-code");
        var etag = await Etag(read, cookie);
        _client.DefaultRequestHeaders.Authorization = new("Bearer", users[1].AccessKey);
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Get, "/api/v1/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Put(read, "", etag)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, Workspace)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, Workspace, cookie: platform)).StatusCode);
        foreach (var token in new[] { "", cookie })
        {
            var roster = Admins(first);
            foreach (var suffix in new[] { "", "/history", "/eligible?q=Test" })
            {
                Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, roster + suffix, cookie: token)).StatusCode);
            }
            Assert.Equal(HttpStatusCode.Unauthorized, (await Change(roster, token, await Etag(roster, platform), Guid.NewGuid(), users[1].UserId)).StatusCode);
        }
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Get, elsewhere, cookie: cookie)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Put(elsewhere, cookie, etag)).StatusCode);
        Assert.Equal(HttpStatusCode.PreconditionRequired, (await Put(read, cookie, null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Put(read, cookie, etag, false)).StatusCode);
        var parallel = await Task.WhenAll(Put(read, cookie, etag), Put(read, cookie, etag));
        Assert.Single(parallel, r => r.StatusCode == HttpStatusCode.PreconditionFailed);
        var ok = Assert.Single(parallel, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Equal(new DescriptionView(first, "గ్రామ సమాచారం", 1), await _client.GetFromJsonAsync<DescriptionView>(publicRoute, Ct));
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VilloraDbContext>();
        Assert.Single(await db.Set<SecurityEvent>().Where(e => e.Action == "village-description.update" && e.ActorId == id.ToString("N")).ToListAsync(Ct));
        db.Add(new ResidentRelationship { UserId = id, VillageId = other });
        await db.SaveChangesAsync(Ct);
        await Grant(other, id, platform);
        Assert.Equal(2, (await (await Send(HttpMethod.Get, Workspace, cookie: cookie)).Content.ReadFromJsonAsync<WorkspaceVillage[]>(Ct))!.Length);
        var route = Admins(first);
        Assert.Equal(HttpStatusCode.OK, (await Change(route, platform, await Etag(route, platform), Guid.NewGuid(), users[1].UserId, id)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Put(read, cookie, ok.Headers.ETag!.Tag)).StatusCode);
        var otherTag = await Etag(elsewhere, cookie);
        _clock.Now = _clock.Now.AddMinutes(5).AddSeconds(1);
        Assert.Equal(HttpStatusCode.Forbidden, (await Put(elsewhere, cookie, otherTag)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Get, elsewhere, cookie: cookie)).StatusCode);
        foreach (var code in new[] { "700003", "700004" })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"/api/v1/villages/{villages[code]}/description", Ct)).StatusCode);
        }
        await db.Set<RevenueVillage>().Where(v => v.Id == first).ExecuteUpdateAsync(x => x.SetProperty(v => v.PresentInSource, false), Ct);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync(publicRoute, Ct)).StatusCode);
    }
    [Theory]
    [InlineData("enrollment")]
    [InlineData("relationship")]
    [InlineData("account")]
    [InlineData("assignment")]
    public async Task Waiting_edit_rechecks_authority_after_concurrent_removal(string kind)
    {
        var (villages, users, platform) = await SetupRoles();
        var id = users[0].UserId;
        var village = villages["700001"];
        await Grant(village, id, platform);
        Assert.True(await VillageOperator(id, "bootstrap"));
        var cookie = await ConfirmVillage(id, Bundle("village-bundle"), "v-code");
        var read = $"{Workspace}/{village}/description";
        var tag = await Etag(read, cookie);
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VilloraDbContext>();
        await using var tx = await db.Database.BeginTransactionAsync(Ct);
        _ = kind switch
        {
            "enrollment" => await db.Set<Enrollment>().Where(x => x.UserId == id).ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, _clock.Now), Ct),
            "relationship" => await db.Set<ResidentRelationship>().Where(x => x.UserId == id).ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, _clock.Now), Ct),
            "account" => await db.Set<User>().Where(x => x.Id == id).ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, UserStatus.Disabled), Ct),
            _ => await db.Set<VillageAdmin>().Where(x => x.UserId == id).ExecuteDeleteAsync(Ct),
        };
        var pending = Put(read, cookie, tag);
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
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Get, read, cookie: cookie)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, Workspace, cookie: cookie)).StatusCode);
        Assert.Empty(await db.Set<VillageDescription>().ToListAsync(Ct));
        Assert.False(await db.Set<SecurityEvent>().AnyAsync(x => x.Action == "village-description.update", Ct));
    }
    [Fact]
    public async Task Upgrade_from_assignment_baseline_keeps_singleton_and_adds_empty_tables()
    {
        var connection = await _pg!.CreateDatabaseAsync(Ct);
        await using var db = new VilloraDbContext(new DbContextOptionsBuilder<VilloraDbContext>().UseNpgsql(connection).Options);
        await db.GetService<IMigrator>().MigrateAsync("20261231204430_VillageAdminAssignments", Ct);
        db.Add(new PlatformStaff { Name = "prior", Revoked = true, PasswordHash = "", WrappedSeed = [] });
        await db.SaveChangesAsync(Ct);
        await db.Database.MigrateAsync(Ct);
        Assert.True(await db.Set<PlatformStaff>().AnyAsync(x => x.Slot == 1 && x.Name == "prior" && x.Revoked, Ct));
        Assert.Empty(await db.Set<VillageStaff>().ToListAsync(Ct));
        Assert.Empty(await db.Set<VillageDescription>().ToListAsync(Ct));
    }
}
