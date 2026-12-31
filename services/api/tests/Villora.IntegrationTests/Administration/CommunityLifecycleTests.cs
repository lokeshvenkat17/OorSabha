using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Villora.Api.Administration;
using Villora.Api.Community;
using Villora.Api.DirectoryContacts;
using Villora.Api.Persistence;
using Villora.Modules.Administration.Domain;
using Villora.Modules.Audit.Domain;
using Villora.Modules.Community.Application;
using Villora.Modules.Community.Domain;
using Villora.Modules.Directory;
using Villora.Modules.Geography.Domain;
using Villora.Modules.Geography.Import;
using Villora.Modules.Identity.Domain;
using Villora.Tests.Fixtures;
namespace Villora.IntegrationTests.Administration;

public sealed partial class StaffTests
{
    private const string Communities = Admin + "/communities";
    private Task<HttpResponseMessage> Transition(Guid village, string cookie, string state, string? tag, string reason = "PILOT-2", bool csrf = true) =>
        Send(HttpMethod.Put, $"{Communities}/{village}", JsonContent.Create(new CommunityTransition(state, reason)), cookie: cookie, etag: tag, csrfHeaders: csrf);
    private async Task<string> SetState(Guid village, string platform, string state, string tag)
    {
        using var changed = await Transition(village, platform, state, tag);
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        Assert.Equal(state, (await changed.Content.ReadFromJsonAsync<CommunityLifecycleView>(Ct))!.State);
        return changed.Headers.ETag!.Tag;
    }
    [Fact]
    public async Task Lifecycle_separates_staff_preparation_from_publication_and_restores_only_current_grants()
    {
        var (villages, users, platform) = await SetupRoles();
        var village = villages["700001"];
        var other = villages["700002"];
        var route = $"{Communities}/{village}";
        var workspace = $"{Workspace}/{village}/description";
        var description = $"/api/v1/villages/{village}/description";
        var contacts = $"/api/v1/villages/{village}/contacts";
        var rows = await (await Send(HttpMethod.Get, Communities, cookie: platform)).Content.ReadFromJsonAsync<CommunityLifecycleView[]>(Ct);
        Assert.Equal([village, other], rows!.Select(r => r.VillageId));
        Assert.All(rows!, row => { Assert.Equal(CommunityLifecycle.Public, row.State); Assert.Equal(0, row.Version); });
        await Grant(village, users[0].UserId, platform);
        var cookie = await ContactStaff(users[0].UserId, "community-staff");
        _client.DefaultRequestHeaders.Authorization = new("Bearer", users[0].AccessKey);
        var body = new SelectVillageRequest(village);
        Assert.Equal(HttpStatusCode.OK, (await _client.PutAsJsonAsync("/api/v1/me/village", body, Ct)).StatusCode);
        using var scope = _app.Services.CreateScope();
        var selection = scope.ServiceProvider.GetRequiredService<VillageSelection>();
        var db = scope.ServiceProvider.GetRequiredService<VilloraDbContext>();
        var tag = await Etag(route, platform);
        var rosterTag = await Etag(Admins(village), platform);
        foreach (var denied in new[] { "", cookie })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, Communities, cookie: denied)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, route, cookie: denied)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await Transition(village, denied, CommunityLifecycle.Suspended, tag)).StatusCode);
        }
        foreach (var id in new[] { villages["700003"], villages["700004"], Guid.NewGuid() })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Get, $"{Communities}/{id}", cookie: platform)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await Transition(id, platform, CommunityLifecycle.Unpublished, tag)).StatusCode);
        }
        Assert.Equal(HttpStatusCode.Forbidden, (await Transition(village, platform, CommunityLifecycle.Suspended, tag, csrf: false)).StatusCode);
        Assert.Equal(HttpStatusCode.PreconditionRequired, (await Transition(village, platform, CommunityLifecycle.Suspended, null)).StatusCode);
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await Transition(village, platform, CommunityLifecycle.Suspended, await Etag($"{Communities}/{other}", platform))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Transition(village, platform, CommunityLifecycle.Suspended, tag, "not a ticket")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Transition(village, platform, "unknown", tag)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Transition(village, platform, CommunityLifecycle.Public, tag)).StatusCode);
        Assert.Empty(await db.Set<CommunityLifecycle>().ToListAsync(Ct));
        var race = await Task.WhenAll(Transition(village, platform, CommunityLifecycle.Unpublished, tag), Transition(village, platform, CommunityLifecycle.Unpublished, tag));
        tag = Assert.Single(race, r => r.StatusCode == HttpStatusCode.OK).Headers.ETag!.Tag;
        Assert.Single(race, r => r.StatusCode == HttpStatusCode.PreconditionFailed);
        Assert.False(await selection.HasResidentAccessAsync(users[0].UserId, village, Ct));
        Assert.Null((await _client.GetFromJsonAsync<SelectedVillage>("/api/v1/me/village", Ct))!.VillageId);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.PutAsJsonAsync("/api/v1/me/village", body, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync(description, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync(contacts, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Put(workspace, cookie, await Etag(workspace, cookie))).StatusCode);
        tag = await SetState(village, platform, CommunityLifecycle.Draft, tag);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Get, workspace, cookie: cookie)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Transition(village, platform, CommunityLifecycle.Public, tag)).StatusCode);
        tag = await SetState(village, platform, CommunityLifecycle.Unpublished, tag);
        tag = await SetState(village, platform, CommunityLifecycle.Public, tag);
        Assert.Equal(village, (await _client.GetFromJsonAsync<SelectedVillage>("/api/v1/me/village", Ct))!.VillageId);
        tag = await SetState(village, platform, CommunityLifecycle.Suspended, tag);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync(description, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync(contacts, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync($"/api/v1/villages/{village}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync($"/api/v1/daily-needs/sellers?villageId={village}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync($"/api/v1/villages/{other}/description", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Change(Admins(village), platform, rosterTag, Guid.NewGuid(), users[1].UserId)).StatusCode);
        Assert.False(await selection.HasResidentAccessAsync(users[0].UserId, village, Ct));
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, Workspace, cookie: cookie)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Transition(village, platform, CommunityLifecycle.Public, tag)).StatusCode);
        tag = await SetState(village, platform, CommunityLifecycle.Unpublished, tag);
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Get, workspace, cookie: cookie)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync(description, Ct)).StatusCode);
        // Reactivation restores only otherwise eligible relationships; the lifecycle never reissues a grant.
        await db.Set<ResidentRelationship>().Where(r => r.UserId == users[1].UserId).ExecuteUpdateAsync(s => s.SetProperty(r => r.RevokedAt, _clock.Now), Ct);
        tag = await SetState(village, platform, CommunityLifecycle.Public, tag);
        Assert.True(await selection.HasResidentAccessAsync(users[0].UserId, village, Ct));
        Assert.False(await selection.HasResidentAccessAsync(users[1].UserId, village, Ct));
        Assert.Equal("గ్రామ సమాచారం", (await _client.GetFromJsonAsync<DescriptionView>(description, Ct))!.Description);
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync(contacts, Ct)).StatusCode);
        _clock.Now = _clock.Now.AddMinutes(5).AddSeconds(1);
        Assert.Equal(HttpStatusCode.Forbidden, (await Transition(village, platform, CommunityLifecycle.Suspended, tag)).StatusCode);
        var lifecycle = await db.Set<CommunityLifecycle>().SingleAsync(Ct);
        Assert.Equal(7, lifecycle.Version);
        var events = await db.Set<SecurityEvent>().Where(e => e.TargetType == "community").ToListAsync(Ct);
        Assert.Equal(7, events.Count);
        Assert.All(events, e =>
        {
            Assert.Equal("named-admin", e.ActorId);
            Assert.StartsWith(village.ToString("N"), e.TargetId, StringComparison.Ordinal);
            Assert.Equal("PILOT-2", e.Reason);
            Assert.False(string.IsNullOrEmpty(e.CorrelationId));
            Assert.NotEqual(default, e.OccurredAt);
        });
    }
    // Observe the actual wait chain, rather than assuming FIFO from sleeps or request start order.
    private static async Task<int> BlockedBy(VilloraDbContext db, int blocker)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        while (true)
        {
            var pid = await db.Database.SqlQuery<int>($"""
                SELECT pid AS "Value" FROM pg_locks WHERE NOT granted AND {blocker} = ANY(pg_blocking_pids(pid))
                """).FirstOrDefaultAsync(timeout.Token);
            if (pid != 0)
            {
                return pid;
            }
            await Task.Delay(10, timeout.Token);
        }
    }
    [Theory]
    [InlineData("description", false)]
    [InlineData("description", true)]
    [InlineData("contact", false)]
    [InlineData("selection", false)]
    [InlineData("assignment", false)]
    public async Task Lifecycle_suspension_already_in_flight_blocks_protected_writer(string kind, bool explicitOverride)
    {
        var (villages, users, platform) = await SetupRoles();
        var village = villages["700001"];
        var id = users[0].UserId;
        await Grant(village, id, platform);
        var cookie = await ContactStaff(id, "race-staff");
        var edit = $"{Workspace}/{village}/description";
        var descTag = await Etag(edit, cookie);
        var rosterTag = await Etag(Admins(village), platform);
        var tag = await Etag($"{Communities}/{village}", platform);
        if (explicitOverride)
        {
            tag = await SetState(village, platform, CommunityLifecycle.Unpublished, tag);
            tag = await SetState(village, platform, CommunityLifecycle.Public, tag);
        }
        // This user has neither a preference nor a relationship with the suspended target.
        _client.DefaultRequestHeaders.Authorization = new("Bearer", users[3].AccessKey);
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VilloraDbContext>();
        await using var tx = await db.Database.BeginTransactionAsync(Ct);
        var gate = await db.Database.SqlQueryRaw<int>("SELECT pg_backend_pid() AS \"Value\"").SingleAsync(Ct);
        await db.Database.ExecuteSqlRawAsync("LOCK TABLE administration.community_lifecycle IN SHARE MODE", Ct);
        var suspend = Transition(village, platform, CommunityLifecycle.Suspended, tag);
        var transitionPid = await BlockedBy(db, gate); // transition has locked geo village, cannot save lifecycle yet
        var write = kind switch
        {
            "description" => Put(edit, cookie, descTag),
            "contact" => Send(HttpMethod.Put, $"{Workspace}/{village}/contacts/{Guid.NewGuid()}/draft", JsonContent.Create(new ContactDraft(0, "TEST-1", "school-office",
                "Sample School", "+91-8577-200000", "https://example.gov.in/school", "institution-published-office-landline", _clock.Now.AddHours(1), _clock.Now.AddDays(1))), cookie: cookie),
            "assignment" => Change(Admins(village), platform, rosterTag, Guid.NewGuid(), users[1].UserId),
            _ => _client.PutAsJsonAsync("/api/v1/me/village", new SelectVillageRequest(village), Ct),
        };
        await BlockedBy(db, transitionPid);
        await tx.CommitAsync(Ct);
        Assert.Equal(HttpStatusCode.OK, (await suspend).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await write).StatusCode);
        Assert.False(await db.Set<VillageDescription>().AnyAsync(Ct));
        Assert.False(await db.Set<ContactRevision>().AnyAsync(Ct));
        Assert.False(await db.Set<VillagePreference>().AnyAsync(Ct));
        Assert.False(await db.Set<ResidentRelationship>().AnyAsync(r => r.UserId == users[3].UserId && r.VillageId == village, Ct));
        Assert.Equal(id, (await db.Set<VillageAdmin>().SingleAsync(Ct)).UserId);
        Assert.False(await db.Set<SecurityEvent>().AnyAsync(e => e.Action == "directory.draft" || e.Action == "village-description.update", Ct));
    }
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Lifecycle_writer_rechecks_revocation_or_freshness_after_waiting(bool revoke)
    {
        var (villages, _, platform) = await SetupRoles();
        var village = villages["700001"];
        var tag = await Etag($"{Communities}/{village}", platform);
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VilloraDbContext>();
        await using var tx = await db.Database.BeginTransactionAsync(Ct);
        var gate = await db.Database.SqlQueryRaw<int>("SELECT pg_backend_pid() AS \"Value\"").SingleAsync(Ct);
        if (revoke)
        {
            await db.Set<PlatformStaff>().ExecuteUpdateAsync(s => s.SetProperty(row => row.Revoked, true), Ct);
        }
        else
        {
            await scope.ServiceProvider.GetRequiredService<CommunityScope>().PinAsync(village, Ct);
        }
        var pending = Transition(village, platform, CommunityLifecycle.Suspended, tag);
        await BlockedBy(db, gate);
        if (!revoke)
        {
            _clock.Now = _clock.Now.AddMinutes(5).AddSeconds(1);
        }
        await tx.CommitAsync(Ct);
        Assert.Equal(revoke ? HttpStatusCode.Unauthorized : HttpStatusCode.Forbidden, (await pending).StatusCode);
        Assert.Empty(await db.Set<CommunityLifecycle>().ToListAsync(Ct));
        Assert.False(await db.Set<SecurityEvent>().AnyAsync(e => e.TargetType == "community", Ct));
    }
    [Fact]
    public async Task Lifecycle_migration_fresh_and_upgrade_keep_existing_grants_content_and_geography_unchanged()
    {
        using var scope = _app.Services.CreateScope();
        var fresh = scope.ServiceProvider.GetRequiredService<VilloraDbContext>();
        Assert.Empty(await fresh.Database.GetPendingMigrationsAsync(Ct));
        Assert.Empty(await fresh.Set<CommunityLifecycle>().ToListAsync(Ct));
        var connection = await _pg!.CreateDatabaseAsync(Ct);
        await using var db = new VilloraDbContext(new DbContextOptionsBuilder<VilloraDbContext>().UseNpgsql(connection).Options);
        await db.GetService<IMigrator>().MigrateAsync("20261231215535_ReviewedInstitutionalContacts", Ct);
        using var lgd = new SyntheticLgd();
        var snapshot = LgdSnapshotBuilder.Build(lgd.Write(), SyntheticLgd.StateCode);
        await ReferencePromoter.PromoteAsync(db, snapshot, new(null, snapshot.Fingerprint, "test", "test", "corr"), _clock, false, Ct);
        var previous = await db.Set<RevenueVillage>().OrderBy(v => v.Id).Select(v => new { v.Id, v.LgdCode, v.NameEn }).ToListAsync(Ct);
        var village = previous.First().Id;
        var user = Guid.NewGuid();
        db.Add(new User { Id = user, DisplayName = "Test resident", CreatedAt = _clock.Now, StatusChangedAt = _clock.Now });
        db.Add(new ResidentRelationship { UserId = user, VillageId = village });
        db.Add(new VillagePreference { UserId = user, VillageId = village });
        db.Add(new VillageAdmin { UserId = user, VillageId = village });
        db.Add(new VillageDescription { VillageId = village, Version = 4, Description = "Existing description" });
        await db.SaveChangesAsync(Ct);
        db.ChangeTracker.Clear();
        const string target = "20261231222505_CommunityLifecycle";
        Assert.Equal(target, (await db.Database.GetPendingMigrationsAsync(Ct)).First());
        await db.GetService<IMigrator>().MigrateAsync(target, Ct);
        Assert.Empty(await db.Set<CommunityLifecycle>().ToListAsync(Ct));
        Assert.Equal(user, (await db.Set<VillageAdmin>().SingleAsync(Ct)).UserId);
        Assert.Null((await db.Set<ResidentRelationship>().SingleAsync(Ct)).RevokedAt);
        Assert.Equal(village, (await db.Set<VillagePreference>().SingleAsync(Ct)).VillageId);
        var description = await db.Set<VillageDescription>().SingleAsync(Ct);
        Assert.Equal("Existing description", description.Description);
        Assert.Equal(4, description.Version);
        Assert.Equal(previous, await db.Set<RevenueVillage>().OrderBy(v => v.Id).Select(v => new { v.Id, v.LgdCode, v.NameEn }).ToListAsync(Ct));
    }
}
