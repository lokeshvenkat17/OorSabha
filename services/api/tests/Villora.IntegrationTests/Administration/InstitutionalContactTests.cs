using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Villora.Api.Administration;
using Villora.Api.DirectoryContacts;
using Villora.Api.Hosting;
using Villora.Api.Persistence;
using Villora.Modules.Audit.Domain;
using Villora.Modules.Directory;
using Villora.Modules.Geography.Domain;
using Villora.Modules.Geography.Import;
using Villora.Tests.Fixtures;
namespace Villora.IntegrationTests.Administration;

public sealed partial class StaffTests
{
    private async Task<string> ContactStaff(Guid user, string name)
    {
        using var scope = _app.Services.CreateScope();
        var path = Path.Combine(_dir, name);
        Assert.True(await StaffCommand.ExecuteAsync(scope.ServiceProvider, ["bootstrap", name, "operator", "TEST-1", path], Ct, user));
        var factors = Bundle(name);
        StaffSecrets.WriteNew(path + ".confirm", Code(factors));
        Assert.True(await StaffCommand.ExecuteAsync(scope.ServiceProvider, ["confirm", name, "operator", "TEST-1", path + ".confirm"], Ct, user));
        _clock.Now = _clock.Now.AddMinutes(1);
        using var response = await Send(HttpMethod.Post, Admin + "/workspace/login", JsonContent.Create(new { name, password = factors[0], code = Code(factors) }));
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        return response.Headers.GetValues("Set-Cookie").Single().Split(';')[0];
    }
    [Fact]
    public async Task Institutional_contacts_enforce_independent_review_scoped_access_and_concurrent_versions()
    {
        var (villages, users, platform) = await SetupRoles();
        var village = villages["700001"];
        var other = villages["700002"];
        await Grant(village, users[0].UserId, platform);
        await Grant(village, users[1].UserId, platform);
        var author = await ContactStaff(users[0].UserId, "first-office");
        var reviewer = await ContactStaff(users[1].UserId, "second-office");
        var list = $"{Workspace}/{village}/contacts";
        var publicRoute = $"/api/v1/villages/{village}/contacts";
        var route = list + "/" + Guid.NewGuid();
        var draft = new ContactDraft(0, "TEST-2", "school-office", "Sample School", "+91-8577-200000", "https://example.gov.in/school",
            "institution-published-office-landline", _clock.Now.AddHours(1), _clock.Now.AddDays(1));
        Task<HttpResponseMessage> Save(ContactDraft input, string cookie, bool csrf = true) => Send(HttpMethod.Put, route + "/draft", JsonContent.Create(input), cookie: cookie, csrfHeaders: csrf);
        Task<HttpResponseMessage> Act(string action, int version, string cookie) => Send(HttpMethod.Post, route + "/" + action, JsonContent.Create(new ContactDecision(version, "TEST-3")), cookie: cookie);
        async Task<IReadOnlyList<PublicContact>> Public() => (await _client.GetFromJsonAsync<PagedResult<PublicContact>>(publicRoute, Ct))!.Items;
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Get, $"{Workspace}/{other}/contacts", cookie: author)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Put, $"{Workspace}/{other}/contacts/{Guid.NewGuid()}/draft", JsonContent.Create(draft), cookie: author)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Save(draft, author, false)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Save(draft, platform)).StatusCode);
        foreach (var invalid in new[] { draft with { OfficeLandline = "+91-9000000000" }, draft with { SourceUrl = "https://bad.invalid/gov.in" },
            draft with { Institution = "<office>" }, draft with { PublicationBasis = "phone consent" }, draft with { Category = "resident" } })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await Save(invalid, author)).StatusCode);
        }
        Assert.Equal(HttpStatusCode.OK, (await Save(draft, author)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Act("review", 1, author)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Act("publish", 1, reviewer)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Act("review", 1, reviewer)).StatusCode);
        Assert.Empty(await Public());
        var race = await Task.WhenAll(Act("publish", 2, author), Act("publish", 2, reviewer));
        Assert.Single(race, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Single(race, r => r.StatusCode == HttpStatusCode.Conflict);
        Assert.Equal(draft.Institution, Assert.Single(await Public()).Contact.Institution);
        var correction = draft with { Institution = "Renamed School", ExpectedVersion = 3 };
        Assert.Equal(HttpStatusCode.OK, (await Save(correction, author)).StatusCode);
        Assert.Equal(draft.Institution, Assert.Single(await Public()).Contact.Institution);
        Assert.Equal(HttpStatusCode.OK, (await Act("review", 4, reviewer)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Act("publish", 5, author)).StatusCode);
        Assert.Equal(correction.Institution, Assert.Single(await Public()).Contact.Institution);
        Assert.Equal(HttpStatusCode.OK, (await Save(draft with { ExpectedVersion = 6 }, author)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Act("withdraw", 7, reviewer)).StatusCode);
        Assert.Empty(await Public());
        Assert.Equal(HttpStatusCode.OK, (await Save(draft with { ExpectedVersion = 8 }, author)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Act("review", 9, reviewer)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Act("publish", 10, reviewer)).StatusCode);
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VilloraDbContext>();
        Assert.Equal(11, await db.Set<SecurityEvent>().CountAsync(e => e.Action.StartsWith("directory."), Ct));
        // Publish a second contact whose expiry precedes its next review, and traverse both public pages.
        route = list + "/" + Guid.NewGuid();
        Assert.Equal(HttpStatusCode.OK, (await Save(draft with { ExpiresAt = _clock.Now.AddMinutes(5) }, author)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Act("review", 1, reviewer)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Act("publish", 2, author)).StatusCode);
        var first = (await _client.GetFromJsonAsync<PagedResult<PublicContact>>(publicRoute + "?limit=1", Ct))!;
        Assert.True(first.Page.HasMore);
        var suffix = "?limit=1&cursor=" + first.Page.NextCursor;
        var second = (await _client.GetFromJsonAsync<PagedResult<PublicContact>>(publicRoute + suffix, Ct))!;
        Assert.False(second.Page.HasMore);
        Assert.NotEqual(Assert.Single(first.Items).ContactId, Assert.Single(second.Items).ContactId);
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.GetAsync($"/api/v1/villages/{other}/contacts" + suffix, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Get, list + suffix, cookie: reviewer)).StatusCode);
        var staffPage = await (await Send(HttpMethod.Get, list + "?limit=1", cookie: reviewer)).Content.ReadFromJsonAsync<PagedResult<StaffContact>>(Ct);
        Assert.True(staffPage!.Page.HasMore);
        Assert.Equal("published", Assert.Single(staffPage.Items).State);
        var roster = Admins(village);
        Assert.Equal(HttpStatusCode.OK, (await Change(roster, platform, await Etag(roster, platform), Guid.NewGuid(), null, users[0].UserId)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Act("withdraw", 3, author)).StatusCode);
        _clock.Now = _clock.Now.AddMinutes(6);
        Assert.Equal(HttpStatusCode.Forbidden, (await Act("withdraw", 3, reviewer)).StatusCode);
        Assert.Single(await Public());
        _clock.Now = draft.NextReviewAt;
        Assert.Empty(await Public());
        await db.Set<RevenueVillage>().Where(v => v.Id == village).ExecuteUpdateAsync(s => s.SetProperty(v => v.PresentInSource, false), Ct);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync(publicRoute, Ct)).StatusCode);
    }

    [Fact]
    public async Task Institutional_contacts_upgrade_from_workspace_baseline_preserves_imported_geography()
    {
        var connection = await _pg!.CreateDatabaseAsync(Ct);
        await using var db = new VilloraDbContext(new DbContextOptionsBuilder<VilloraDbContext>().UseNpgsql(connection).Options);
        await db.GetService<IMigrator>().MigrateAsync("20261231211110_VillageStaffWorkspace", Ct);
        using var lgd = new SyntheticLgd();
        var snapshot = LgdSnapshotBuilder.Build(lgd.Write(), SyntheticLgd.StateCode);
        await ReferencePromoter.PromoteAsync(db, snapshot, new(null, snapshot.Fingerprint, "test", "test", "corr"), _clock, false, Ct);
        var prior = await db.Set<RevenueVillage>().OrderBy(v => v.Id).Select(v => new { v.Id, v.LgdCode, v.NameEn }).ToListAsync(Ct);
        Assert.NotEmpty(prior);
        const string target = "20261231215535_ReviewedInstitutionalContacts";
        Assert.Equal(target, (await db.Database.GetPendingMigrationsAsync(Ct)).First());
        await db.GetService<IMigrator>().MigrateAsync(target, Ct);
        Assert.Empty(await db.Set<ContactRevision>().ToListAsync(Ct));
        Assert.Equal(prior, await db.Set<RevenueVillage>().OrderBy(v => v.Id).Select(v => new { v.Id, v.LgdCode, v.NameEn }).ToListAsync(Ct));
    }
}
