using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Villora.Api.Community;
using Villora.Api.Identity;
using Villora.Api.Persistence;
using Villora.IntegrationTests.Support;
using Villora.Modules.Community.Application;
using Villora.Modules.Community.Domain;
using Villora.Modules.Geography.Domain;
using Villora.Modules.Geography.Import;
using Villora.Modules.Identity.Application;
using Villora.Modules.Identity.Domain;
using Villora.Tests.Fixtures;
namespace Villora.IntegrationTests.Community;

public sealed partial class VillageSelectionTests : IAsyncLifetime
{
    private const string Path = "/api/v1/me/village";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly string _hashKey = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
    private TestPostgres? _postgres;
    private WebApplicationFactory<Program> _factory = null!;
    private Dictionary<string, Guid> _villages = [];
    public async ValueTask InitializeAsync()
    {
        _postgres = await TestPostgres.StartAsync(Ct);
        if (_postgres is null)
        {
            Assert.Skip(TestPostgres.SkipReason);
        }
        var cs = await _postgres.CreateDatabaseAsync(Ct);
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, c) =>
            c.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Villora"] = cs,
                ["Identity:TokenHashKey"] = _hashKey,
                ["Geography:Publication:SubdistrictCodes:0"] = "8001",
                ["Geography:Publication:SubdistrictCodes:1"] = "8002",
                ["Community:ActiveVillageCodes:0"] = "700001",
                ["Community:ActiveVillageCodes:1"] = "700002",
                ["Community:ActiveVillageCodes:2"] = "700004", // active but outside publication
            })));
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VilloraDbContext>();
        await db.Database.MigrateAsync(Ct);
        using var lgd = new SyntheticLgd();
        var snapshot = LgdSnapshotBuilder.Build(lgd.Write(), SyntheticLgd.StateCode);
        await ReferencePromoter.PromoteAsync(db, snapshot, new(null, snapshot.Fingerprint, "test", "test", "corr"), TimeProvider.System, false, Ct);
        _villages = await db.Set<RevenueVillage>().ToDictionaryAsync(v => v.LgdCode, v => v.Id, Ct);
        foreach (var subject in new[] { "first", "second" })
        {
            db.Add(new Enrollment
            {
                Id = Guid.CreateVersion7(),
                Issuer = "test",
                Subject = subject,
                DisplayName = subject,
                EnrolledBy = "test",
                Reason = "test",
                CreatedAt = DateTimeOffset.UtcNow
            });
        }
        await db.SaveChangesAsync(Ct);
    }
    public async ValueTask DisposeAsync()
    {
        if (_factory is not null)
        {
            await _factory.DisposeAsync();
        }
        if (_postgres is not null)
        {
            await _postgres.DisposeAsync();
        }
    }
    private async Task<IssuedKeys> LoginAsync(string subject, string channel = SessionChannel.Native)
    {
        using var scope = _factory.Services.CreateScope();
        var sessions = scope.ServiceProvider.GetRequiredService<SessionService>();
        var result = await sessions.StartAsync(scope.ServiceProvider.GetRequiredService<VilloraDbContext>(), "test", subject,
            DateTimeOffset.UtcNow, channel, "corr", Ct);
        Assert.Equal(StartOutcome.Started, result.Outcome);
        return result.Keys!;
    }
    private static async Task<Guid?> GetAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<SelectedVillage>(Path, Ct))!.VillageId;
    private static async Task SelectAsync(HttpClient client, Guid id)
    {
        using var response = await client.PutAsJsonAsync(Path, new { villageId = id }, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(id, (await response.Content.ReadFromJsonAsync<SelectedVillage>(Ct))!.VillageId);
    }
    [Fact]
    public async Task Concurrent_selections_preserve_relationships_and_preference_across_sessions()
    {
        var first = await LoginAsync("first");
        var second = await LoginAsync("second");
        using var a = _factory.CreateClient();
        using var b = _factory.CreateClient();
        a.DefaultRequestHeaders.Authorization = new("Bearer", first.AccessKey);
        b.DefaultRequestHeaders.Authorization = new("Bearer", second.AccessKey);
        var one = _villages["700001"];
        var two = _villages["700002"];
        Assert.Null(await GetAsync(a));
        await Task.WhenAll(SelectAsync(a, one), SelectAsync(a, two), SelectAsync(a, two));
        Assert.Contains(await GetAsync(a), new Guid?[] { one, two });
        Assert.Null(await GetAsync(b));
        await SelectAsync(b, two);
        await SelectAsync(a, one);
        await SelectAsync(a, one);
        Assert.Equal(two, await GetAsync(b));
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VilloraDbContext>();
        Assert.Equal(2, await db.Set<ResidentRelationship>().CountAsync(r => r.UserId == first.UserId, Ct));
        Assert.Equal(2, await db.Set<VillagePreference>().CountAsync(Ct));
        var access = scope.ServiceProvider.GetRequiredService<VillageSelection>();
        Assert.True(await access.HasResidentAccessAsync(first.UserId, two, Ct));
        Assert.False(await access.HasResidentAccessAsync(second.UserId, one, Ct));
        using var rotated = await a.PostAsJsonAsync("/api/v1/auth/sessions/refresh", new { refreshToken = first.RefreshKey }, Ct);
        rotated.EnsureSuccessStatusCode();
        a.DefaultRequestHeaders.Authorization = new("Bearer", (await rotated.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("accessToken").GetString());
        Assert.Equal(one, await GetAsync(a));
        using var logout = await a.DeleteAsync("/api/v1/auth/sessions/current", Ct);
        logout.EnsureSuccessStatusCode();
        using var denied = await a.GetAsync(Path, Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
        a.DefaultRequestHeaders.Authorization = new("Bearer", (await LoginAsync("first")).AccessKey);
        Assert.Equal(one, await GetAsync(a));
    }
    [Fact]
    public async Task Stale_scope_and_revocation_deny_access_without_changing_the_preference()
    {
        var actor = await LoginAsync("first");
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", actor.AccessKey);
        var one = _villages["700001"];
        var two = _villages["700002"];
        await SelectAsync(client, one);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VilloraDbContext>();
        var access = scope.ServiceProvider.GetRequiredService<VillageSelection>();
        await db.Set<RevenueVillage>().Where(v => v.Id == two).ExecuteUpdateAsync(s => s.SetProperty(v => v.PresentInSource, false), Ct);
        foreach (var id in new[] { two, _villages["700004"], _villages["700003"], Guid.NewGuid() })
        {
            using var denied = await client.PutAsJsonAsync(Path, new { villageId = id }, Ct);
            Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);
            Assert.Equal("not_found", (await denied.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
        }
        Assert.Equal(one, await GetAsync(client));
        await db.Set<RevenueVillage>().Where(v => v.Id == one).ExecuteUpdateAsync(s => s.SetProperty(v => v.PresentInSource, false), Ct);
        Assert.Null(await GetAsync(client));
        Assert.False(await access.HasResidentAccessAsync(actor.UserId, one, Ct));
        await db.Set<RevenueVillage>().Where(v => v.Id == one).ExecuteUpdateAsync(s => s.SetProperty(v => v.PresentInSource, true), Ct);
        // A still-present child cannot confer access through a retired parent.
        await db.Set<District>().ExecuteUpdateAsync(s => s.SetProperty(d => d.PresentInSource, false), Ct);
        Assert.Null(await GetAsync(client));
        Assert.False(await access.HasResidentAccessAsync(actor.UserId, one, Ct));
        using var absentParent = await client.PutAsJsonAsync(Path, new { villageId = one }, Ct);
        Assert.Equal(HttpStatusCode.NotFound, absentParent.StatusCode);
        await db.Set<District>().ExecuteUpdateAsync(s => s.SetProperty(d => d.PresentInSource, true), Ct);
        await db.Set<ResidentRelationship>().ExecuteUpdateAsync(s => s.SetProperty(r => r.RevokedAt, DateTimeOffset.UtcNow), Ct);
        Assert.Null(await GetAsync(client));
        using var revoked = await client.PutAsJsonAsync(Path, new { villageId = one }, Ct);
        Assert.Equal(HttpStatusCode.NotFound, revoked.StatusCode);
        Assert.False(await access.HasResidentAccessAsync(actor.UserId, one, Ct));
        Assert.Single(await db.Set<ResidentRelationship>().ToListAsync(Ct));
    }
    [Fact]
    public async Task Restart_with_default_empty_activation_hides_existing_selection()
    {
        var keys = await LoginAsync("first");
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", keys.AccessKey);
        var id = _villages["700001"];
        await SelectAsync(client, id);
        using var scope = _factory.Services.CreateScope();
        var cs = scope.ServiceProvider.GetRequiredService<VilloraDbContext>().Database.GetConnectionString();
        using var restarted = new WebApplicationFactory<Program>().WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, c) =>
            c.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Villora"] = cs,
                ["Identity:TokenHashKey"] = _hashKey,
                ["Geography:Publication:SubdistrictCodes:0"] = "8001",
            })));
        using var after = restarted.CreateClient();
        after.DefaultRequestHeaders.Authorization = new("Bearer", keys.AccessKey);
        Assert.Null(await GetAsync(after));
        using var inactive = await after.PutAsJsonAsync(Path, new { villageId = id }, Ct);
        Assert.Equal(HttpStatusCode.NotFound, inactive.StatusCode);
        using var oversized = _factory.WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, c) =>
            c.AddInMemoryCollection(new Dictionary<string, string?> { ["Community:ActiveVillageCodes:3"] = "700005" })));
        Assert.Contains("Community:ActiveVillageCodes", Assert.Throws<InvalidOperationException>(() => oversized.CreateClient()).Message,
            StringComparison.Ordinal);
    }
    [Fact]
    public async Task Anonymous_and_spoofed_writes_fail_and_cookie_writes_require_same_origin_csrf()
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new("https://localhost"), HandleCookies = false });
        var villageId = _villages["700001"];
        using var anon = await client.GetAsync(Path, Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, anon.StatusCode);
        using var anonPut = await client.PutAsJsonAsync(Path, new { villageId }, Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, anonPut.StatusCode);
        var keys = await LoginAsync("first", SessionChannel.Web);
        using var csrf = await client.GetAsync("/api/v1/auth/csrf", Ct);
        var csrfCookie = csrf.Headers.GetValues("Set-Cookie").Single().Split(';')[0];
        client.DefaultRequestHeaders.Add("Cookie", $"{SessionCookies.Access}={keys.AccessKey}; {csrfCookie}");
        client.DefaultRequestHeaders.Add("Origin", "https://localhost");
        using var missing = await client.PutAsJsonAsync(Path, new { villageId }, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, missing.StatusCode);
        client.DefaultRequestHeaders.Add(CsrfProtection.HeaderName, (await csrf.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("csrfToken").GetString());
        client.DefaultRequestHeaders.Remove("Origin");
        client.DefaultRequestHeaders.Add("Origin", "https://elsewhere.example");
        using var cross = await client.PutAsJsonAsync(Path, new { villageId }, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, cross.StatusCode);
        Assert.Null(await GetAsync(client));
        client.DefaultRequestHeaders.Remove("Origin");
        client.DefaultRequestHeaders.Add("Origin", "https://localhost");
        using var spoofed = await client.PutAsJsonAsync(Path, new { villageId, userId = Guid.NewGuid() }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, spoofed.StatusCode);
        await SelectAsync(client, villageId);
    }
}
