using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

namespace Villora.Api.Identity;

/// <summary>
/// A configured test identity: an Indian mobile number, its code and the stable subject it signs in as. Values come
/// from user-secrets (local) or the host's secret settings (hosted preview), never from Git.
/// </summary>
public sealed record TestPersona(string Phone, string Code, string Subject);

public enum TestNumberMode
{
    /// <summary>Development only, on the developer's machine.</summary>
    Local,

    /// <summary>The hosted preview (ADR 0010): stricter codes and daily caps across all numbers.</summary>
    HostedPreview,
}

/// <summary>Limits that differ between modes. Per-number limits are the same in both.</summary>
public sealed record TestNumberOptions(TestNumberMode Mode, int ChallengesPerDay, int FailuresPerDay, int FailuresPerNumberPerDay)
{
    public static TestNumberOptions Local { get; } = new(TestNumberMode.Local, int.MaxValue, int.MaxValue, int.MaxValue);

    public static TestNumberOptions HostedPreview(int challengesPerDay, int failuresPerDay) =>
        new(TestNumberMode.HostedPreview, challengesPerDay, failuresPerDay, FailuresPerNumberPerDayDefault);

    public const int FailuresPerNumberPerDayDefault = 10;

    /// <summary>Each mode has its own issuer, so a local identity can never sign in to the hosted preview or back.</summary>
    public string Issuer => Mode == TestNumberMode.Local ? TestNumberSignIn.LocalIssuer : TestNumberSignIn.PreviewIssuer;
}

public enum ChallengeStartOutcome
{
    Started,
    InvalidPhone,
    Throttled,
}

public sealed record ChallengeStart(ChallengeStartOutcome Outcome, string? ChallengeId, DateTimeOffset ExpiresAt, DateTimeOffset ResendAfter, TimeSpan RetryAfter);

public enum ChallengeVerifyOutcome
{
    Verified,
    Invalid,
    Throttled,
}

public sealed record ChallengeVerify(ChallengeVerifyOutcome Outcome, string? Proof, TimeSpan RetryAfter);

public sealed record ProofIdentity(string Issuer, string Subject, DateTimeOffset AuthenticatedAt);

/// <summary>
/// In-memory stand-in for a managed OTP provider, behind the same boundary a real SMS provider will use. It sends
/// nothing and does not prove phone ownership: it compares the entered code with a configured test persona. Answers
/// are the same for known and unknown numbers, and an unknown number can never verify. A successful verify returns a
/// one-use proof that only <see cref="ConsumeProof"/> accepts, once. Sign-in still needs a database enrollment for
/// the persona's subject, so configuring a number alone does not create an account.
/// </summary>
public sealed class TestNumberSignIn(IReadOnlyList<TestPersona> personas, TimeProvider clock, TestNumberOptions? options = null)
{
    public const string LocalIssuer = "urn:villora:local-fake";
    public const string PreviewIssuer = "urn:villora:hosted-preview";

    private readonly TestNumberOptions _options = options ?? TestNumberOptions.Local;

    public TestNumberMode Mode => _options.Mode;

    public string Issuer => _options.Issuer;

    public static readonly TimeSpan ChallengeLifetime = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan ResendInterval = TimeSpan.FromMinutes(1);
    public static readonly TimeSpan ProofLifetime = TimeSpan.FromMinutes(2);
    public static readonly TimeSpan Cooldown = TimeSpan.FromMinutes(15);
    public const int StartsPerHour = 3;
    public const int AttemptsPerChallenge = 5;
    private const int MaxTracked = 10_000;

    private readonly byte[] _key = RandomNumberGenerator.GetBytes(32);
    private readonly ConcurrentDictionary<string, Challenge> _challenges = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, PhoneState> _phones = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, ProofIdentity> _proofs = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();

    private sealed class Challenge
    {
        public required string PhoneKey { get; init; }
        public required string? Subject { get; init; }
        public required string? Code { get; init; }
        public required DateTimeOffset ExpiresAt { get; init; }
        public int Attempts { get; set; }
    }

    private sealed class PhoneState
    {
        public List<DateTimeOffset> Starts { get; } = [];
        public DateTimeOffset CooldownUntil { get; set; }
        public DateOnly FailureDay { get; set; }
        public int FailuresToday { get; set; }
    }

    // Counters across all numbers for the current UTC day (hosted preview caps).
    private DateOnly _day;
    private int _challengesToday;
    private int _failuresToday;

    private void RollDay(DateTimeOffset now)
    {
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        if (today != _day)
        {
            _day = today;
            _challengesToday = 0;
            _failuresToday = 0;
        }
    }

    private static TimeSpan UntilTomorrow(DateTimeOffset now) =>
        new DateTimeOffset(now.UtcDateTime.Date.AddDays(1), TimeSpan.Zero) - now;

    public ChallengeStart Start(string? phone)
    {
        if (!IndianMobileNumber.TryNormalize(phone, out var e164))
        {
            return new ChallengeStart(ChallengeStartOutcome.InvalidPhone, null, default, default, TimeSpan.Zero);
        }

        var now = clock.GetUtcNow();
        var phoneKey = Keyed("phone", e164);
        lock (_gate)
        {
            Prune(now);
            RollDay(now);
            if (_challengesToday >= _options.ChallengesPerDay || _failuresToday >= _options.FailuresPerDay)
            {
                // Daily cap reached: sign-in pauses for everyone until tomorrow (UTC) instead of allowing guessing.
                return Throttled(UntilTomorrow(now));
            }

            var state = _phones.GetOrAdd(phoneKey, _ => new PhoneState());
            if (state.FailureDay == DateOnly.FromDateTime(now.UtcDateTime) && state.FailuresToday >= _options.FailuresPerNumberPerDay)
            {
                return Throttled(UntilTomorrow(now));
            }

            state.Starts.RemoveAll(t => t <= now - TimeSpan.FromHours(1));
            if (state.CooldownUntil > now)
            {
                return Throttled(state.CooldownUntil - now);
            }

            if (state.Starts.Count > 0 && state.Starts[^1] > now - ResendInterval)
            {
                return Throttled(state.Starts[^1] + ResendInterval - now);
            }

            if (state.Starts.Count >= StartsPerHour)
            {
                return Throttled(state.Starts[0] + TimeSpan.FromHours(1) - now);
            }

            state.Starts.Add(now);
            _challengesToday++;
            var persona = personas.FirstOrDefault(p => p.Phone == e164);
            var id = Guid.CreateVersion7().ToString("N");
            _challenges[id] = new Challenge
            {
                PhoneKey = phoneKey,
                Subject = persona?.Subject,
                Code = persona?.Code,
                ExpiresAt = now + ChallengeLifetime,
            };
            return new ChallengeStart(ChallengeStartOutcome.Started, id, now + ChallengeLifetime, now + ResendInterval, TimeSpan.Zero);
        }
    }

    public ChallengeVerify Verify(string challengeId, string? code)
    {
        var now = clock.GetUtcNow();
        lock (_gate)
        {
            if (!_challenges.TryGetValue(challengeId, out var challenge) || challenge.ExpiresAt <= now)
            {
                return new ChallengeVerify(ChallengeVerifyOutcome.Invalid, null, TimeSpan.Zero);
            }

            if (_phones.TryGetValue(challenge.PhoneKey, out var state) && state.CooldownUntil > now)
            {
                return new ChallengeVerify(ChallengeVerifyOutcome.Throttled, null, state.CooldownUntil - now);
            }

            challenge.Attempts++;
            if (challenge.Subject is not null && challenge.Code is not null && FixedTimeEquals(challenge.Code, code ?? string.Empty))
            {
                _challenges.TryRemove(challengeId, out _);
                var proof = "vlp_" + Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
                _proofs[Keyed("proof", proof)] = new ProofIdentity(_options.Issuer, challenge.Subject, now);
                return new ChallengeVerify(ChallengeVerifyOutcome.Verified, proof, TimeSpan.Zero);
            }

            RollDay(now);
            _failuresToday++;
            var phone = _phones.GetOrAdd(challenge.PhoneKey, _ => new PhoneState());
            var today = DateOnly.FromDateTime(now.UtcDateTime);
            if (phone.FailureDay != today)
            {
                phone.FailureDay = today;
                phone.FailuresToday = 0;
            }

            phone.FailuresToday++;
            if (challenge.Attempts >= AttemptsPerChallenge)
            {
                _challenges.TryRemove(challengeId, out _);
                _phones.GetOrAdd(challenge.PhoneKey, _ => new PhoneState()).CooldownUntil = now + Cooldown;
            }

            return new ChallengeVerify(ChallengeVerifyOutcome.Invalid, null, TimeSpan.Zero);
        }
    }

    /// <summary>Returns the identity for a proof exactly once, or null if unknown, used or expired.</summary>
    public ProofIdentity? ConsumeProof(string? proof)
    {
        if (string.IsNullOrEmpty(proof) || proof.Length > 128 || !_proofs.TryRemove(Keyed("proof", proof), out var identity))
        {
            return null;
        }

        return identity.AuthenticatedAt + ProofLifetime > clock.GetUtcNow() ? identity : null;
    }

    private static ChallengeStart Throttled(TimeSpan retryAfter) =>
        new(ChallengeStartOutcome.Throttled, null, default, default, retryAfter);

    // Bounded memory: drop expired challenges and proofs, and refuse to grow without limit.
    private void Prune(DateTimeOffset now)
    {
        foreach (var (id, c) in _challenges)
        {
            if (c.ExpiresAt <= now)
            {
                _challenges.TryRemove(id, out _);
            }
        }

        foreach (var (key, p) in _proofs)
        {
            if (p.AuthenticatedAt + ProofLifetime <= now)
            {
                _proofs.TryRemove(key, out _);
            }
        }

        if (_phones.Count > MaxTracked)
        {
            foreach (var (key, s) in _phones)
            {
                if (s.CooldownUntil <= now && s.Starts.All(t => t <= now - TimeSpan.FromHours(1)))
                {
                    _phones.TryRemove(key, out _);
                }
            }
        }
    }

    private string Keyed(string purpose, string value) =>
        Convert.ToHexString(HMACSHA256.HashData(_key, Encoding.UTF8.GetBytes(purpose + ":" + value)));

    private static bool FixedTimeEquals(string expected, string actual) =>
        CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(Encoding.UTF8.GetBytes(expected)), SHA256.HashData(Encoding.UTF8.GetBytes(actual)));
}

/// <summary>Normalizes an Indian mobile number (national, 0-prefixed or +91 form) to E.164.</summary>
public static class IndianMobileNumber
{
    public static bool TryNormalize(string? input, out string e164)
    {
        e164 = string.Empty;
        if (string.IsNullOrWhiteSpace(input) || input.Length > 20)
        {
            return false;
        }

        var digits = new StringBuilder();
        foreach (var ch in input)
        {
            if (char.IsAsciiDigit(ch))
            {
                digits.Append(ch);
            }
            else if (ch is not (' ' or '-' or '+' or '(' or ')'))
            {
                return false;
            }
        }

        var d = digits.ToString();
        if (d.Length == 12 && d.StartsWith("91", StringComparison.Ordinal))
        {
            d = d[2..];
        }
        else if (d.Length == 11 && d.StartsWith('0'))
        {
            d = d[1..];
        }

        if (d.Length != 10 || d[0] is < '6' or > '9')
        {
            return false;
        }

        e164 = "+91" + d;
        return true;
    }
}
