using System.Net;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Villora.Api.Administration;
using Villora.Api.Persistence;
using Villora.Modules.Administration.Domain;
using Villora.Modules.Audit.Domain;

namespace Villora.IntegrationTests.Administration;

public sealed partial class StaffTests
{
    private sealed class Signers : IDisposable
    {
        internal RSA OperatorKey { get; } = RSA.Create(3072);
        internal RSA ApproverKey { get; } = RSA.Create(3072);
        internal StaffCommand.SuccessionPins Pins => new("isolated", "operator-one", "approver-two",
            Convert.ToBase64String(OperatorKey.ExportSubjectPublicKeyInfo()), Convert.ToBase64String(ApproverKey.ExportSubjectPublicKeyInfo()));

        public void Dispose()
        {
            OperatorKey.Dispose();
            ApproverKey.Dispose();
        }
    }

    private string PrivatePath(string name) => Path.Combine(_dir, name);
    private async Task<bool> Succession(StaffCommand.SuccessionPins pins, params string[] args)
    {
        using var scope = _app.Services.CreateScope();
        return await StaffCommand.SuccessionAsync(scope.ServiceProvider, args, pins, Ct);
    }
    private Task<bool> Request(StaffCommand.SuccessionPins pins, string file = "request") =>
        Succession(pins, "succession-request", "named-admin", "successor", "TEST-3", PrivatePath(file));
    private Task<bool> Transfer(StaffCommand.SuccessionPins pins, string file = "request", string bundle = "next", string approval = "second") =>
        Succession(pins, "succeed", PrivatePath(file), PrivatePath("first"), PrivatePath(approval), PrivatePath(bundle));
    private void Sign(RSA key, string signature, string request = "request") => StaffSecrets.WriteNew(PrivatePath(signature),
        Convert.ToBase64String(key.SignData(File.ReadAllBytes(PrivatePath(request)), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)));

    [Fact]
    public async Task Succession_race_commits_once_expires_session_and_requires_new_factors()
    {
        using var signers = new Signers();
        var pins = signers.Pins;
        Assert.False(await Request(pins)); // Succession cannot create an initial assignment.
        Assert.True(await Operator("bootstrap"));
        var old = Bundle();
        await Confirm(old, "code");
        _clock.Now = _clock.Now.AddMinutes(1);
        var login = await Login(old);
        var cookie = login.Headers.GetValues("Set-Cookie").Single().Split(';')[0];
        Assert.True(await Request(pins));
        Sign(signers.OperatorKey, "first");
        Sign(signers.ApproverKey, "second");
        var race = await Task.WhenAll(Transfer(pins), Transfer(pins, bundle: "other"));
        Assert.Single(race, x => x);
        Assert.False(File.Exists(PrivatePath(race[0] ? "other" : "next")));
        Assert.False(await Transfer(pins, bundle: "replayed"));
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, Admin + "/me", cookie: cookie)).StatusCode);
        var current = Bundle(race[0] ? "next" : "other");
        Assert.Equal(HttpStatusCode.Unauthorized, (await Login(current, name: "successor")).StatusCode);
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VilloraDbContext>();
        var row = await db.Set<PlatformStaff>().AsNoTracking().SingleAsync(Ct);
        Assert.True(row.Slot == 1 && row.Name == "successor" && !row.Revoked && !row.Confirmed
            && row.SessionDigest is null && row.AuthenticatedAt is null && row.SessionEnd is null && row.LastStep == -1);
        Assert.True(current[0] != old[0] && current[1] != old[1]);
        var approvals = await db.Set<SecurityEvent>().Where(e => e.Action == "staff.succession-approved" || e.Action == "staff.succeed").ToListAsync(Ct);
        Assert.Equal(2, approvals.Count);
        Assert.Single(approvals.Select(a => a.CorrelationId).Distinct());
        Assert.All(approvals, e => Assert.True(e.TargetType == "PlatformAdmin" && e.Reason == "TEST-3" && e.OccurredAt == row.WindowEnd));
        Assert.Contains(approvals, e => e.Action == "staff.succession-approved" && e.ActorId == pins.Approver && e.TargetId == "named-admin");
        Assert.Contains(approvals, e => e.Action == "staff.succeed" && e.ActorId == pins.Operator && e.TargetId == "successor");
        StaffSecrets.WriteNew(PrivatePath("confirm-next"), Code(current));
        Assert.True(await StaffCommand.ExecuteAsync(scope.ServiceProvider, ["confirm", "successor", pins.Operator, "TEST-3", PrivatePath("confirm-next")], Ct));
        _clock.Now = _clock.Now.AddMinutes(1);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Login(old)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Login(old, name: "successor")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Login(current, name: "successor")).StatusCode);
        Assert.False(await Operator("bootstrap", "again"));
    }

    [Fact]
    public async Task Succession_rejects_wrong_key_tampering_stale_version_expiry_and_unsafe_files()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        using var signers = new Signers();
        var pins = signers.Pins;
        Assert.True(await Operator("bootstrap"));
        Assert.False(await Request(pins with { Approver = pins.Operator }));
        Assert.False(await Request(pins with { ApproverSpki = pins.OperatorSpki }));
        Assert.False(await Request(pins with { Approver = "successor" }));
        Assert.True(await Request(pins));
        Sign(signers.OperatorKey, "first");
        Sign(signers.ApproverKey, "second");
        Assert.False(await Transfer(pins, approval: "first"));
        var original = StaffSecrets.ReadPrivate(PrivatePath("request"));
        StaffSecrets.WriteNew(PrivatePath("tampered"), original.Replace("successor", "other-person", StringComparison.Ordinal));
        Assert.False(await Transfer(pins, "tampered"));
        Assert.False(await Transfer(pins with { Deployment = "elsewhere" }));
        var issued = _clock.Now;
        _clock.Now = issued.AddMinutes(10);
        Assert.False(await Transfer(pins));
        _clock.Now = issued;
        File.CreateSymbolicLink(PrivatePath("link"), PrivatePath("second"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Transfer(pins, approval: "link"));
        File.SetUnixFileMode(PrivatePath("second"), UnixFileMode.UserRead | UnixFileMode.GroupRead);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Transfer(pins));
        File.SetUnixFileMode(PrivatePath("second"), UnixFileMode.UserRead);
        await Assert.ThrowsAsync<IOException>(() => Transfer(pins, bundle: "request"));
        Assert.True(await Operator("recover", "rotated")); // same name and pending state, different row version
        Assert.False(await Transfer(pins));
        Assert.False(File.Exists(PrivatePath("next")));
        Assert.Equal(2, await StaffCommand.RunAsync(["village", Guid.NewGuid().ToString("D"), "succession-request", "old", "new", "ticket", PrivatePath("request")]));
    }

    [Fact]
    public async Task Succession_after_revocation_preserves_slot_and_rolls_back_if_audit_fails()
    {
        using var signers = new Signers();
        var pins = signers.Pins;
        Assert.True(await Operator("bootstrap"));
        Assert.True(await Operator("revoke"));
        Assert.False(await Operator("bootstrap", "again"));
        Assert.True(await Request(pins));
        Sign(signers.OperatorKey, "first");
        Sign(signers.ApproverKey, "second");
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<VilloraDbContext>();
        // In this test's disposable database only, fail the last audit write.
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE audit.security_events ADD CONSTRAINT fail_test CHECK (action <> 'staff.succeed')", Ct);
        await Assert.ThrowsAsync<DbUpdateException>(() => Transfer(pins, bundle: "uncommitted"));
        var before = await db.Set<PlatformStaff>().AsNoTracking().SingleAsync(Ct);
        Assert.True(before.Revoked && before.Slot == 1 && before.Name == "named-admin" && before.PasswordHash.Length == 0);
        Assert.False(await db.Set<SecurityEvent>().AnyAsync(e => e.Action == "staff.succession-approved", Ct));
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE audit.security_events DROP CONSTRAINT fail_test", Ct);
        Assert.True(await Transfer(pins));
        var after = await db.Set<PlatformStaff>().AsNoTracking().SingleAsync(Ct);
        Assert.True(!after.Revoked && !after.Confirmed && after.Name == "successor" && after.Slot == before.Slot);
        Assert.False(await Operator("bootstrap", "unused"));
    }
}
