using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OtpNet;
using Villora.Api.Administration;
using Villora.Api.Persistence;
using Villora.IntegrationTests.Support;
using Villora.Modules.Administration.Domain;
using Villora.Modules.Audit.Domain;

namespace Villora.IntegrationTests.Administration;

public sealed partial class StaffTests : IAsyncLifetime
{
    private const string Origin = "https://staff.example.invalid";
    private const string Admin = "/api/v1/admin";
    private readonly string _dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".oorsabha-test-" + Guid.NewGuid().ToString("N"));
    private readonly Clock _clock = new();
    private TestPostgres? _pg;
    private WebApplicationFactory<Program> _app = null!;
    private HttpClient _client = null!;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private sealed class Clock : TimeProvider
    {
        internal DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    public async ValueTask InitializeAsync()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Operator files require Unix permissions.");
            return;
        }
        _pg = await TestPostgres.StartAsync(Ct);
        if (_pg is null)
        {
            Assert.Skip(TestPostgres.SkipReason);
        }
        var connection = await _pg.CreateDatabaseAsync(Ct);
        Directory.CreateDirectory(_dir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var key = Path.Combine(_dir, "key");
        using var rsa = RSA.Create(3072);
        StaffSecrets.WriteNew(key, rsa.ExportPkcs8PrivateKeyPem());
        _app = new WebApplicationFactory<Program>().WithWebHostBuilder(b => b
            .ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Villora"] = connection,
                ["Geography:Publication:SubdistrictCodes:0"] = "8001",
                ["Community:ActiveVillageCodes:0"] = "700001",
                ["Community:ActiveVillageCodes:1"] = "700004",
                ["Community:ActiveVillageCodes:2"] = "700002",
                ["Identity:TokenHashKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
                ["Staff:Origin"] = Origin,
                ["Staff:KeyFile"] = key,
            })).ConfigureServices(s => s.AddSingleton<TimeProvider>(_clock)));
        _client = _app.CreateClient(new() { BaseAddress = new(Origin), HandleCookies = false });
        using var scope = _app.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<VilloraDbContext>().Database.MigrateAsync(Ct);
    }

    public async ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);
        _client?.Dispose();
        if (_app is not null)
        {
            await _app.DisposeAsync();
        }
        if (_pg is not null)
        {
            await _pg.DisposeAsync();
        }
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, true);
        }
    }

    private async Task<bool> Operator(string action, string file = "bundle")
    {
        using var scope = _app.Services.CreateScope();
        return await StaffCommand.ExecuteAsync(scope.ServiceProvider, [action, "named-admin", "named-operator", "TEST-1", Path.Combine(_dir, file)], Ct);
    }

    private string[] Bundle(string file = "bundle") => File.ReadAllLines(Path.Combine(_dir, file));
    private string Code(string[] bundle) => new Totp(Base32Encoding.ToBytes(bundle[1])).ComputeTotp(_clock.Now.UtcDateTime);
    private async Task Confirm(string[] bundle, string file)
    {
        StaffSecrets.WriteNew(Path.Combine(_dir, file), Code(bundle));
        Assert.True(await Operator("confirm", file));
    }

    private Task<HttpResponseMessage> Login(string[] bundle, string? origin = Origin, string? header = "1", string? name = "named-admin") =>
        Send(HttpMethod.Post, Admin + "/login", JsonContent.Create(new { name, password = bundle[0], code = Code(bundle) }), origin, header);

    private async Task<HttpResponseMessage> Send(HttpMethod method, string route, HttpContent? body = null, string? origin = Origin, string? header = "1", string? cookie = null, string? etag = null, Guid? requestId = null, bool csrfHeaders = true)
    {
        using var req = new HttpRequestMessage(method, route) { Content = body };
        if (origin is not null)
        {
            req.Headers.Add("Origin", origin);
        }
        if (header is not null)
        {
            req.Headers.Add("X-Staff-Request", header);
        }
        if (etag is not null)
        {
            req.Headers.Add("If-Match", etag);
        }
        if (requestId.HasValue)
        {
            req.Headers.Add("Idempotency-Key", requestId.ToString());
        }
        if (csrfHeaders && method != HttpMethod.Get && header is not null)
        {
            using var bootstrap = await _client.GetAsync("/api/v1/auth/csrf", Ct);
            var csrf = await bootstrap.Content.ReadFromJsonAsync<Villora.Api.Identity.CsrfResponse>(Ct);
            req.Headers.Add("X-CSRF-Token", csrf!.CsrfToken);
            var contextCookie = bootstrap.Headers.GetValues("Set-Cookie").Single().Split(';')[0];
            cookie = string.IsNullOrEmpty(cookie) ? contextCookie : cookie + "; " + contextCookie;
        }
        if (!string.IsNullOrEmpty(cookie))
        {
            req.Headers.Add("Cookie", cookie);
        }
        return await _client.SendAsync(req, Ct);
    }

    [Fact]
    public async Task Operator_cli_emits_no_credentials_and_requires_private_confirmation_file()
    {
        var config = _app.Services.GetRequiredService<IConfiguration>();
        async Task<int> Run(string action, string file)
        {
            var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var arg in new[] { typeof(Program).Assembly.Location, "staff", action, "named-admin", "operator", "TEST-2", Path.Combine(_dir, file) })
            {
                start.ArgumentList.Add(arg);
            }
            start.Environment["ConnectionStrings__Villora"] = config.GetConnectionString("Villora");
            start.Environment["Staff__KeyFile"] = config["Staff:KeyFile"];
            using var child = Process.Start(start)!;
            var stdout = child.StandardOutput.ReadToEndAsync(Ct);
            var stderr = child.StandardError.ReadToEndAsync(Ct);
            await child.WaitForExitAsync(Ct);
            // Assert predicates only: no child output or file contents in failure diagnostics.
            Assert.True((await stdout).Length == 0);
            Assert.True((await stderr).Trim() is "" or "Staff operation failed. Check configuration, database and private files.");
            return child.ExitCode;
        }
        Assert.Equal(0, await Run("bootstrap", "bundle"));
        var bundle = Bundle();
        var codePath = Path.Combine(_dir, "confirm");
        StaffSecrets.WriteNew(codePath, new Totp(Base32Encoding.ToBytes(bundle[1])).ComputeTotp());
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(Path.Combine(_dir, "bundle")));
            File.SetUnixFileMode(codePath, UnixFileMode.UserRead | UnixFileMode.GroupRead);
            Assert.Equal(1, await Run("confirm", "confirm"));
            File.SetUnixFileMode(codePath, UnixFileMode.UserRead);
        }
        Assert.Equal(0, await Run("confirm", "confirm"));
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VilloraDbContext>();
        var row = await db.Set<PlatformStaff>().SingleAsync(Ct);
        Assert.True(row.Confirmed && row.PasswordHash != bundle[0] && !row.WrappedSeed.SequenceEqual(Base32Encoding.ToBytes(bundle[1])));
    }

    [Fact]
    public async Task Upgrade_preserves_prior_records_and_creates_no_implicit_assignment()
    {
        // A separate empty database, never downgrade an installation.
        var connection = await _pg!.CreateDatabaseAsync(Ct);
        await using var db = new VilloraDbContext(new DbContextOptionsBuilder<VilloraDbContext>().UseNpgsql(connection).Options);
        await db.GetService<IMigrator>().MigrateAsync("20261231181821_AddResidentVillageSelection", Ct);
        var id = Guid.NewGuid();
        db.Add(new SecurityEvent { Id = id, Action = "existing", OccurredAt = _clock.Now });
        await db.SaveChangesAsync(Ct);
        await db.Database.MigrateAsync(Ct);
        Assert.Empty(await db.Set<PlatformStaff>().ToListAsync(Ct));
        Assert.True(await db.Set<SecurityEvent>().AnyAsync(x => x.Id == id, Ct));
    }

    [Fact]
    public async Task Only_one_bootstrap_and_one_use_of_a_code_recovery_and_revocation_invalidate_sessions()
    {
        var race = await Task.WhenAll(Operator("bootstrap"), Operator("bootstrap", "other"));
        Assert.Single(race, x => x);
        var bundle = Bundle(race[0] ? "bundle" : "other");
        Assert.Equal(HttpStatusCode.Unauthorized, (await Login(bundle)).StatusCode);
        await Confirm(bundle, "code");
        Assert.Equal(HttpStatusCode.Unauthorized, (await Login(bundle)).StatusCode); // confirmation consumed its step
        _clock.Now = _clock.Now.AddMinutes(1);
        var logins = await Task.WhenAll(Login(bundle), Login(bundle));
        var ok = Assert.Single(logins, x => x.StatusCode == HttpStatusCode.NoContent);
        Assert.Single(logins, x => x.StatusCode == HttpStatusCode.Unauthorized);
        var set = ok.Headers.GetValues("Set-Cookie").Single();
        // Never put the cookie value in assertion diagnostics.
        Assert.True(set.Contains("httponly", StringComparison.OrdinalIgnoreCase) && set.Contains("secure", StringComparison.OrdinalIgnoreCase)
            && set.Contains("samesite=strict", StringComparison.OrdinalIgnoreCase) && !set.Contains("domain=", StringComparison.OrdinalIgnoreCase));
        var cookie = set.Split(';')[0];
        var me = await Send(HttpMethod.Get, Admin + "/me", cookie: cookie);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        Assert.Equal(new StaffMe("named-admin", "PlatformAdmin"), await me.Content.ReadFromJsonAsync<StaffMe>(Ct));
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, "/api/v1/me", cookie: cookie)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Post, Admin + "/logout", origin: "https://other.invalid", cookie: cookie)).StatusCode);
        Assert.True(await Operator("recover", "rotated"));
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, Admin + "/me", cookie: cookie)).StatusCode);
        var rotated = Bundle("rotated");
        await Confirm(rotated, "new-code");
        _clock.Now = _clock.Now.AddMinutes(2);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Login(bundle)).StatusCode);
        var second = await Login(rotated);
        Assert.Equal(HttpStatusCode.NoContent, second.StatusCode);
        var current = second.Headers.GetValues("Set-Cookie").Single().Split(';')[0];
        Assert.True(await Operator("revoke"));
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, Admin + "/me", cookie: current)).StatusCode);
        Assert.False(await Operator("bootstrap", "unused"));
        Assert.False(await Operator("recover", "unused"));
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VilloraDbContext>();
        Assert.True(await db.Set<SecurityEvent>().AnyAsync(e => e.Action == "staff.recovery-refused" && e.ActorId == "named-operator", Ct));
        Assert.True(await db.Set<SecurityEvent>().AnyAsync(e => e.Action == "staff.recover" && e.ActorId == "named-operator" && e.TargetId == "named-admin" && e.Reason == "TEST-1", Ct));
    }

    [Fact]
    public async Task Csrf_and_resident_credentials_refused_budget_persists_until_window_ends_logout_and_expiry_enforced()
    {
        Assert.True(await Operator("bootstrap"));
        var bundle = Bundle();
        await Confirm(bundle, "code");
        _clock.Now = _clock.Now.AddMinutes(1);
        Assert.Equal(HttpStatusCode.Forbidden, (await Login(bundle, origin: null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Login(bundle, header: null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, Admin + "/me", cookie: "villora_access=resident")).StatusCode);
        var invalidPassword = new[] { "incorrect", bundle[1] };
        Assert.Equal(HttpStatusCode.Unauthorized, (await Login(invalidPassword)).StatusCode);
        // Choose a code that does not match any step in the permitted verification window.
        var totp = new Totp(Base32Encoding.ToBytes(bundle[1]));
        var wrong = Enumerable.Range(0, 4).Select(n => n.ToString("D6", System.Globalization.CultureInfo.InvariantCulture))
            .First(c => !totp.VerifyTotp(_clock.Now.UtcDateTime, c, out _, VerificationWindow.RfcSpecifiedNetworkDelay));
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Post, Admin + "/login",
            JsonContent.Create(new { name = "named-admin", password = bundle[0], code = wrong }))).StatusCode);
        for (var i = 0; i < 4; i++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await Login(bundle, name: "other")).StatusCode);
        }
        Assert.Equal(HttpStatusCode.Unauthorized, (await Login(bundle)).StatusCode);
        _clock.Now = _clock.Now.AddMinutes(6);
        var login = await Login(bundle);
        Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
        var cookie = login.Headers.GetValues("Set-Cookie").Single().Split(';')[0];
        Assert.Equal(HttpStatusCode.NoContent, (await Send(HttpMethod.Post, Admin + "/logout", cookie: cookie)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, Admin + "/me", cookie: cookie)).StatusCode);
        _clock.Now = _clock.Now.AddMinutes(1);
        var again = await Login(bundle);
        Assert.Equal(HttpStatusCode.NoContent, again.StatusCode);
        cookie = again.Headers.GetValues("Set-Cookie").Single().Split(';')[0];
        _clock.Now = _clock.Now.AddMinutes(15);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, Admin + "/me", cookie: cookie)).StatusCode);
    }
}
