using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Villora.Api.Persistence;
using Villora.Modules.Administration.Domain;
using Villora.Modules.Identity.Application;

namespace Villora.Api.Administration;

internal sealed class StaffAccess(VilloraDbContext db, TimeProvider clock, IConfiguration config, ISecurityEventRecorder audit)
{
    internal static PasswordHasher<PlatformStaff> Passwords { get; } = new();
    internal const string Role = "PlatformAdmin";

    // Every credential, throttle, session or assignment change serializes on the same row.
    internal Task<PlatformStaff?> LockAsync(CancellationToken ct) => db.Set<PlatformStaff>()
        .FromSqlRaw("SELECT * FROM administration.platform_staff FOR UPDATE").SingleOrDefaultAsync(ct);

    internal static bool TakeAttempt(PlatformStaff row, DateTimeOffset now)
    {
        if (now >= row.WindowEnd)
        {
            row.Attempts = 0;
            row.WindowEnd = now.AddMinutes(5);
        }
        if (row.Attempts >= 6)
        {
            return false;
        }
        row.Attempts++;
        return true;
    }

    internal void Record(string action, string actorKind, string? actor, PlatformStaff row, string reason, string correlation) =>
        audit.Record(db, new("staff." + action, actorKind, actor, Role, row.Name, reason, correlation));

    internal async Task<(string Token, DateTimeOffset End)?> LoginAsync(StaffLogin input, string correlation, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var row = await LockAsync(ct);
        var now = clock.GetUtcNow();
        if (row is null || row.Revoked || !row.Confirmed || !TakeAttempt(row, now))
        {
            return null;
        }
        long? step = null;
        if (Passwords.VerifyHashedPassword(row, row.PasswordHash, input.Password!) != PasswordVerificationResult.Failed
            && row.Name == input.Name)
        {
            step = StaffSecrets.Verify(config, row.WrappedSeed, input.Code!, now, row.LastStep);
        }
        (string, DateTimeOffset)? session = null;
        if (step.HasValue)
        {
            row.LastStep = step.Value;
            var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            row.SessionDigest = Digest(token);
            row.AuthenticatedAt = now;
            row.SessionEnd = now.AddMinutes(15);
            session = (token, row.SessionEnd.Value);
        }
        Record(session.HasValue ? "login" : "refused", session.HasValue ? "staff" : "unknown", session.HasValue ? row.Name : null,
            row, session.HasValue ? "two factors verified" : "credentials refused", correlation);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return session;
    }

    internal async Task<StaffMe?> CurrentAsync(string? token, CancellationToken ct)
    {
        if (!ValidToken(token))
        {
            return null;
        }
        var hash = Digest(token!);
        var now = clock.GetUtcNow();
        return await db.Set<PlatformStaff>().AsNoTracking().Where(x => x.Confirmed && !x.Revoked && x.SessionEnd > now && x.SessionDigest == hash)
            .Select(x => new StaffMe(x.Name, Role)).SingleOrDefaultAsync(ct);
    }

    internal async Task<bool> LogoutAsync(string? token, string correlation, CancellationToken ct)
    {
        if (!ValidToken(token))
        {
            return false;
        }
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var row = await LockAsync(ct);
        if (row is null || row.Revoked || !row.Confirmed || row.SessionEnd is null || row.SessionEnd <= clock.GetUtcNow() || row.SessionDigest != Digest(token!))
        {
            return false;
        }
        row.SessionEnd = null;
        row.SessionDigest = null;
        Record("logout", "staff", row.Name, row, "staff sign-out", correlation);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return true;
    }

    internal static bool IsCurrent(PlatformStaff? row, string? token, DateTimeOffset now) =>
        row is { Confirmed: true, Revoked: false } && row.SessionEnd > now && ValidToken(token) && row.SessionDigest == Digest(token!);
    private static bool ValidToken(string? token) => token is { Length: 64 } && token.All(char.IsAsciiHexDigitUpper);
    private static string Digest(string token) => Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(token)));
}
