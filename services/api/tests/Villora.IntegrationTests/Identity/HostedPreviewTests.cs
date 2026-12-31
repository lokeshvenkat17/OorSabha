using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace Villora.IntegrationTests.Identity;

/// <summary>
/// The hosted preview configuration in the Production environment, without a database: which sign-in routes exist,
/// which configurations refuse to start, the proxy headers and the served web app.
/// </summary>
public sealed class HostedPreviewTests : IDisposable
{
    private const string Code = "40718263";
    private readonly string _webRoot = Path.Combine(Path.GetTempPath(), "villora-web-" + Guid.NewGuid().ToString("N"));
    private readonly List<IDisposable> _disposables = [];

    public HostedPreviewTests()
    {
        Directory.CreateDirectory(Path.Combine(_webRoot, "_expo", "static", "js"));
        File.WriteAllText(Path.Combine(_webRoot, "index.html"), "<!doctype html><title>OorSabha</title>");
        File.WriteAllText(Path.Combine(_webRoot, "_expo", "static", "js", "app-abc123.js"), "console.log(1)");
    }

    public void Dispose()
    {
        foreach (var d in _disposables)
        {
            d.Dispose();
        }

        Directory.Delete(_webRoot, recursive: true);
    }

    private Dictionary<string, string?> Production(params (string Key, string Value)[] extra)
    {
        var settings = new Dictionary<string, string?>
        {
            // Never contacted: these requests are answered before any database access.
            ["ConnectionStrings:Villora"] = "Host=127.0.0.1;Port=1;Database=none;Username=none;Timeout=1",
            ["Identity:TokenHashKey"] = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)),
            ["Identity:HostedPreview:Enabled"] = "true",
            ["Identity:HostedPreview:Numbers:0:Phone"] = "+919000000001",
            ["Identity:HostedPreview:Numbers:0:Code"] = Code,
            ["Identity:HostedPreview:Numbers:0:Subject"] = "owner",
            ["Hosting:WebAppPath"] = _webRoot,
            ["Hosting:TrustForwardedHeaders"] = "true",
        };
        foreach (var (key, value) in extra)
        {
            settings[key] = value;
        }

        return settings;
    }

    private HttpClient Client(Dictionary<string, string?> settings)
    {
        var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Production");
            b.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(settings));
        });
        _disposables.Add(factory);
        var client = factory.CreateClient();
        _disposables.Add(client);
        return client;
    }

    [Fact]
    public async Task The_hosted_preview_provider_runs_in_production_and_verifies_only_its_configured_code()
    {
        var client = Client(Production());

        using var start = await client.PostAsJsonAsync("/api/v1/auth/otp/challenges", new { phone = "9000000001" }, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Accepted, start.StatusCode);
        using var startBody = JsonDocument.Parse(await start.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var id = startBody.RootElement.GetProperty("challengeId").GetString();

        using var wrong = await client.PostAsJsonAsync($"/api/v1/auth/otp/challenges/{id}/verify", new { otp = "52918374" }, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        using var right = await client.PostAsJsonAsync($"/api/v1/auth/otp/challenges/{id}/verify", new { otp = Code }, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, right.StatusCode);
    }

    [Fact]
    public async Task Without_a_provider_the_challenge_routes_are_absent_in_production()
    {
        var settings = Production(("Identity:HostedPreview:Enabled", "false"));

        using var response = await Client(settings).PostAsJsonAsync("/api/v1/auth/otp/challenges", new { phone = "9000000001" }, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData("Identity:LocalFake:Enabled", "true")] // the local fake in production, or both providers
    [InlineData("Identity:HostedPreview:Numbers:0:Code", "123456")] // weak code
    [InlineData("Identity:TokenHashKey", "")] // no session hashing key
    public void Unsafe_hosted_configuration_stops_startup(string key, string value)
    {
        var settings = Production((key, value));

        Assert.ThrowsAny<Exception>(() => Client(settings));
    }

    [Fact]
    public async Task Behind_the_proxy_the_https_origin_passes_the_csrf_check_and_hsts_is_sent()
    {
        var client = Client(Production());
        using var csrfRequest = new HttpRequestMessage(HttpMethod.Get, "/api/v1/auth/csrf");
        csrfRequest.Headers.Add("X-Forwarded-Proto", "https");
        using var csrf = await client.SendAsync(csrfRequest, TestContext.Current.CancellationToken);
        Assert.True(csrf.Headers.Contains("Strict-Transport-Security"));
        using var csrfBody = JsonDocument.Parse(await csrf.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var token = csrfBody.RootElement.GetProperty("csrfToken").GetString()!;
        var cookie = csrf.Headers.GetValues("Set-Cookie").First().Split(';')[0];

        async Task<HttpStatusCode> ExchangeAsync(string origin)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/web/exchange")
            {
                Content = JsonContent.Create(new { externalToken = "vlp_unknown" }),
            };
            request.Headers.Add("X-Forwarded-Proto", "https");
            request.Headers.Add("Origin", origin);
            request.Headers.Add("X-CSRF-Token", token);
            request.Headers.Add("Cookie", cookie);
            using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
            return response.StatusCode;
        }

        // Same https origin: passes CSRF, then fails only because the proof is unknown.
        Assert.Equal(HttpStatusCode.Unauthorized, await ExchangeAsync("https://localhost"));
        Assert.Equal(HttpStatusCode.Forbidden, await ExchangeAsync("http://localhost"));
    }

    [Fact]
    public async Task The_operations_export_is_served_without_falling_back_to_the_resident_app()
    {
        Directory.CreateDirectory(Path.Combine(_webRoot, "admin"));
        File.WriteAllText(Path.Combine(_webRoot, "admin", "index.html"), "<!doctype html><title>Operations entry</title>");
        var client = Client(Production());
        using var admin = await client.GetAsync("/admin/", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, admin.StatusCode);
        Assert.Contains("Operations entry", await admin.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
        using var missing = await client.GetAsync("/admin/not-a-page", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task The_web_app_is_served_with_caching_rules_and_api_paths_stay_problems()
    {
        var client = Client(Production());

        using var index = await client.GetAsync("/daily-needs", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, index.StatusCode);
        Assert.Contains("no-cache", index.Headers.CacheControl!.ToString(), StringComparison.Ordinal);
        Assert.Contains("frame-ancestors 'none'", index.Headers.GetValues("Content-Security-Policy").Single(), StringComparison.Ordinal);

        using var asset = await client.GetAsync("/_expo/static/js/app-abc123.js", TestContext.Current.CancellationToken);
        Assert.True(asset.Headers.CacheControl!.Public);
        Assert.Equal(TimeSpan.FromDays(365), asset.Headers.CacheControl.MaxAge);

        using var api = await client.GetAsync("/api/v1/not-a-route", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, api.StatusCode);
        Assert.Equal("application/problem+json", api.Content.Headers.ContentType?.MediaType);
    }
}
