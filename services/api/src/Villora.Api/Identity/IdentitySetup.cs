using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Villora.Api.Persistence;
using Villora.Modules.Audit.Domain;
using Villora.Modules.Identity.Application;

namespace Villora.Api.Identity;

/// <summary>
/// Wires sign-in. Configuration:
/// <list type="bullet">
/// <item><c>Identity:TokenHashKey</c>: base64, at least 32 bytes, from user-secrets or the host's secret store.
/// Required outside Development; in Development a random per-process key is used when absent (sessions then end
/// when the API restarts).</item>
/// <item><c>Identity:LocalFake:Enabled</c> and <c>Identity:LocalFake:Personas:{n}:Phone|Code|Subject</c>: the local
/// fake provider. Startup fails if it is enabled outside Development.</item>
/// <item><c>Identity:HostedPreview:Enabled</c> and <c>Identity:HostedPreview:Numbers:{n}:Phone|Code|Subject</c>: the
/// hosted preview provider (ADR 0010), allowed in any environment, with strict codes and daily caps. Never both.</item>
/// </list>
/// </summary>
public static class IdentitySetup
{
    public const string TokenHashKeyKey = "Identity:TokenHashKey";
    public const string LocalFakeSection = "Identity:LocalFake";

    public static IServiceCollection AddVilloraIdentity(this IServiceCollection services)
    {
        services.AddSingleton(sp =>
        {
            var configuration = sp.GetRequiredService<IConfiguration>();
            var environment = sp.GetRequiredService<IHostEnvironment>();
            return new TokenHasher(ReadTokenHashKey(configuration, environment));
        });
        services.AddSingleton(SessionLifetimes.Resident);
        services.AddScoped<ISecurityEventRecorder, DbSecurityEventRecorder>();
        services.AddScoped<SessionService>();
        services.AddSingleton<CsrfProtection>();
        services.AddSingleton(sp => LocalFakeOrNull(
            sp.GetRequiredService<IConfiguration>(), sp.GetRequiredService<IHostEnvironment>(), sp.GetRequiredService<TimeProvider>()));
        return services;
    }

    /// <summary>Fails startup on unsafe configuration instead of on the first sign-in.</summary>
    public static void ValidateIdentityConfiguration(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        // The build-time OpenAPI generator starts the app without secrets; it never serves requests.
        if (System.Reflection.Assembly.GetEntryAssembly()?.GetName().Name == "GetDocument.Insider")
        {
            return;
        }

        _ = app.Services.GetRequiredService<TokenHasher>();
        _ = app.Services.GetRequiredService<TestNumberHolder>();
    }

    private static byte[] ReadTokenHashKey(IConfiguration configuration, IHostEnvironment environment)
    {
        var configured = configuration[TokenHashKeyKey];
        if (string.IsNullOrWhiteSpace(configured))
        {
            if (environment.IsDevelopment())
            {
                return RandomNumberGenerator.GetBytes(32);
            }

            throw new InvalidOperationException($"{TokenHashKeyKey} must be configured outside Development.");
        }

        byte[] key;
        try
        {
            key = Convert.FromBase64String(configured);
        }
        catch (FormatException)
        {
            throw new InvalidOperationException($"{TokenHashKeyKey} must be base64.");
        }

        return key.Length >= 32 ? key : throw new InvalidOperationException($"{TokenHashKeyKey} must be at least 32 bytes.");
    }

    private static TestNumberHolder LocalFakeOrNull(IConfiguration configuration, IHostEnvironment environment, TimeProvider clock)
    {
        var local = configuration.GetSection(LocalFakeSection);
        var hosted = configuration.GetSection(HostedPreviewSection);
        var localEnabled = local.GetValue<bool>("Enabled");
        var hostedEnabled = hosted.GetValue<bool>("Enabled");
        if (localEnabled && hostedEnabled)
        {
            throw new InvalidOperationException($"Enable either {LocalFakeSection} or {HostedPreviewSection}, not both.");
        }

        if (localEnabled)
        {
            if (!environment.IsDevelopment())
            {
                throw new InvalidOperationException("The local fake sign-in provider may only run in Development.");
            }

            return new TestNumberHolder(new TestNumberSignIn(ReadPersonas(local, "Personas", hostedRules: false), clock));
        }

        if (hostedEnabled)
        {
            var personas = ReadPersonas(hosted, "Numbers", hostedRules: true);
            var challengesPerDay = hosted.GetValue("ChallengesPerDay", HostedChallengesPerDayDefault);
            var failuresPerDay = hosted.GetValue("FailuresPerDay", HostedFailuresPerDayDefault);
            if (challengesPerDay is < 1 or > 1000 || failuresPerDay is < 1 or > 500)
            {
                throw new InvalidOperationException($"{HostedPreviewSection}: ChallengesPerDay must be 1-1000 and FailuresPerDay 1-500.");
            }

            return new TestNumberHolder(new TestNumberSignIn(
                personas, clock, TestNumberOptions.HostedPreview(challengesPerDay, failuresPerDay)));
        }

        return new TestNumberHolder(null);
    }

    public const string HostedPreviewSection = "Identity:HostedPreview";
    public const int HostedChallengesPerDayDefault = 200;
    public const int HostedFailuresPerDayDefault = 60;
    public const int MaxHostedNumbers = 50;

    /// <summary>
    /// Reads configured test identities. Hosted-preview codes must be 8-12 digits and not trivially guessable, and
    /// every number and subject must be unique, so no code can be shared and no number can stand in for another.
    /// </summary>
    public static List<TestPersona> ReadPersonas(IConfigurationSection section, string key, bool hostedRules)
    {
        var personas = new List<TestPersona>();
        foreach (var p in section.GetSection(key).GetChildren())
        {
            var code = p["Code"];
            var subject = p["Subject"];
            var where = $"{section.Path}:{key}:{p.Key}";
            if (!IndianMobileNumber.TryNormalize(p["Phone"], out var phone) || string.IsNullOrWhiteSpace(code)
                || string.IsNullOrWhiteSpace(subject) || subject.Length > 64)
            {
                throw new InvalidOperationException($"{where} needs a valid Indian Phone, a Code and a Subject (max 64 characters).");
            }

            if (hostedRules && !IsStrongPreviewCode(code))
            {
                throw new InvalidOperationException($"{where}: hosted preview codes must be 8-12 digits, not one repeated digit or a simple sequence.");
            }

            personas.Add(new TestPersona(phone, code, subject));
        }

        if (personas.Select(x => x.Phone).Distinct().Count() != personas.Count
            || personas.Select(x => x.Subject).Distinct(StringComparer.Ordinal).Count() != personas.Count)
        {
            throw new InvalidOperationException($"{section.Path}:{key}: each phone number and subject must appear once.");
        }

        if (hostedRules && personas.Select(p => p.Code).Distinct(StringComparer.Ordinal).Count() != personas.Count)
        {
            throw new InvalidOperationException($"{section.Path}:{key}: each hosted identity needs its own verification code.");
        }

        if (hostedRules && personas.Count is 0 or > MaxHostedNumbers)
        {
            throw new InvalidOperationException($"{section.Path}:{key}: configure 1-{MaxHostedNumbers} preview numbers.");
        }

        return personas;
    }

    public static bool IsStrongPreviewCode(string code)
    {
        if (code.Length is < 8 or > 12 || !code.All(char.IsAsciiDigit) || code.Distinct().Count() == 1)
        {
            return false;
        }

        // Reject ascending or descending runs such as 12345678 or 98765432.
        var up = true;
        var down = true;
        for (var i = 1; i < code.Length; i++)
        {
            up &= code[i] == (char)(((code[i - 1] - '0' + 1) % 10) + '0');
            down &= code[i] == (char)(((code[i - 1] - '0' + 9) % 10) + '0');
        }

        return !up && !down;
    }
}

/// <summary>The configured test-number provider (local or hosted preview), or null when sign-in has none.</summary>
public sealed record TestNumberHolder(TestNumberSignIn? Provider);

/// <summary>Writes security events into the same DbContext so they commit with the change they describe.</summary>
internal sealed class DbSecurityEventRecorder(TimeProvider clock) : ISecurityEventRecorder
{
    public void Record(DbContext db, SecurityEventInput securityEvent)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(securityEvent);
        db.Add(new SecurityEvent
        {
            Id = Guid.CreateVersion7(),
            OccurredAt = clock.GetUtcNow(),
            Action = securityEvent.Action,
            ActorKind = securityEvent.ActorKind,
            ActorId = securityEvent.ActorId,
            TargetType = securityEvent.TargetType,
            TargetId = securityEvent.TargetId,
            Reason = securityEvent.Reason,
            CorrelationId = securityEvent.CorrelationId,
        });
    }
}

/// <summary>
/// Browser CSRF protection for cookie sessions: the exact same-origin <c>Origin</c> header plus a token that is an
/// HMAC of an HttpOnly context cookie. The context rotates on sign-in and sign-out.
/// </summary>
public sealed class CsrfProtection
{
    public const string HeaderName = "X-CSRF-Token";
    public const string ContextCookie = "villora_csrf";

    private readonly byte[] _key = RandomNumberGenerator.GetBytes(32);

    /// <summary>Returns the token for the current context, creating a context cookie if there is none.</summary>
    public string Issue(HttpContext http, bool rotate = false)
    {
        ArgumentNullException.ThrowIfNull(http);
        var context = rotate ? null : http.Request.Cookies[ContextCookie];
        if (string.IsNullOrEmpty(context) || context.Length > 64)
        {
            context = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
            http.Response.Cookies.Append(ContextCookie, context, SessionCookies.Options("/api/v1", expires: null));
        }

        return TokenFor(context);
    }

    public bool IsValid(HttpContext http)
    {
        ArgumentNullException.ThrowIfNull(http);
        var request = http.Request;
        var expectedOrigin = request.Scheme + "://" + request.Host.Value;
        if (!string.Equals(request.Headers.Origin.ToString(), expectedOrigin, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var context = request.Cookies[ContextCookie];
        var presented = request.Headers[HeaderName].ToString();
        if (string.IsNullOrEmpty(context) || string.IsNullOrEmpty(presented))
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(
            System.Text.Encoding.ASCII.GetBytes(TokenFor(context)), System.Text.Encoding.ASCII.GetBytes(presented));
    }

    public static void Clear(HttpContext http) =>
        http.Response.Cookies.Delete(ContextCookie, SessionCookies.Options("/api/v1", expires: null));

    private string TokenFor(string context) =>
        Convert.ToHexString(HMACSHA256.HashData(_key, System.Text.Encoding.UTF8.GetBytes("csrf:" + context)));
}

/// <summary>Cookie names and flags for browser sessions. Host-only (no Domain), Secure, HttpOnly, SameSite=Strict.</summary>
public static class SessionCookies
{
    public const string Access = "villora_access";
    public const string Refresh = "villora_refresh";
    public const string AccessPath = "/api/v1";
    public const string RefreshPath = "/api/v1/auth/web/refresh";

    public static CookieOptions Options(string path, DateTimeOffset? expires) => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Strict,
        Path = path,
        Expires = expires,
        IsEssential = true,
    };
}
