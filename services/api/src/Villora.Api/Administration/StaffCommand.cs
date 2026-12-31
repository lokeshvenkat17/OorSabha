using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using OtpNet;
using Villora.Api.Community;
using Villora.Api.Geography;
using Villora.Api.Identity;
using Villora.Api.Persistence;
using Villora.Modules.Administration.Domain;
using Villora.Modules.Identity.Application;

namespace Villora.Api.Administration;

internal static partial class StaffCommand
{
    internal static async Task<int> RunAsync(string[] args)
    {
        try
        {
            Guid? villageUser = null;
            if (args.FirstOrDefault() == "village")
            {
                if (args.Length < 3 || !Guid.TryParseExact(args[1], "D", out var id) || id == Guid.Empty)
                {
                    return 2;
                }
                villageUser = id;
                args = args[2..];
            }
            var succession = args.FirstOrDefault() is "succession-request" or "succeed";
            if (succession ? villageUser.HasValue || !ValidSuccessionArgs(args) : !ValidEnrollmentArgs(args))
            {
                return 2;
            }
            var builder = Host.CreateApplicationBuilder(Array.Empty<string>());
            builder.Logging.ClearProviders();
            builder.Services.AddVilloraPersistence(builder.Configuration);
            builder.Services.AddSingleton(TimeProvider.System);
            builder.Services.AddScoped<ISecurityEventRecorder, DbSecurityEventRecorder>();
            builder.Services.AddGeographyPublication();
            builder.Services.AddVillageSelection();
            builder.Services.AddScoped<VillageStaffScope>();
            builder.Services.AddScoped<StaffAccess>();
            using var host = builder.Build();
            using var scope = host.Services.CreateScope();
            if (succession)
            {
                return await SuccessionAsync(scope.ServiceProvider, args, LoadSuccessionPins(), CancellationToken.None) ? 0 : 1;
            }
            return await ExecuteAsync(scope.ServiceProvider, args, CancellationToken.None, villageUser) ? 0 : 1;
        }
        catch (Exception)
        {
            // Never emit exception messages, paths, operator input or credential material.
            await Console.Error.WriteLineAsync("Staff operation failed. Check configuration, database and private files.");
            return 1;
        }
    }

    private static bool ValidEnrollmentArgs(string[] args) => args.Length is 4 or 5
        && args[0] is "bootstrap" or "confirm" or "recover" or "revoke"
        && (args[0] == "revoke") == (args.Length == 4) && args[1..4].All(IsIdentifier);

    internal static bool IsIdentifier(string? s) => s is { Length: > 0 and <= 64 } && char.IsAsciiLetterOrDigit(s[0])
        && s.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.');

    internal static async Task<bool> ExecuteAsync(IServiceProvider services, string[] args, CancellationToken ct, Guid? villageUser = null)
    {
        var db = services.GetRequiredService<VilloraDbContext>();
        var access = services.GetRequiredService<StaffAccess>();
        var config = services.GetRequiredService<IConfiguration>();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var action = args[0];
        if (action == "bootstrap")
        {
            // An empty table has no row to lock. Serialize first use across operator processes.
            await db.Database.ExecuteSqlRawAsync(villageUser.HasValue ? "SELECT pg_advisory_xact_lock(861405, 1)"
                : "LOCK TABLE administration.platform_staff IN SHARE ROW EXCLUSIVE MODE", ct);
        }
        StaffCredential? row = villageUser.HasValue ? await access.LockVillageAsync(args[1], ct) : await access.LockAsync(ct);
        if (villageUser is Guid user && (row is VillageStaff existing && existing.UserId != user
            || action == "bootstrap" && await db.Set<VillageStaff>().AnyAsync(x => x.UserId == user, ct)
            || action != "revoke" && !await services.GetRequiredService<VillageStaffScope>().PinAsync(user, null, ct)))
        {
            return false;
        }
        if (action == "bootstrap" ? row is not null : row is null || row.Revoked || row.Name != args[1])
        {
            if (action == "recover" && row is not null)
            {
                access.Record("recovery-refused", "operator", args[2], row, args[3], Guid.NewGuid().ToString("N"));
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
            }
            return false;
        }
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow();
        var success = true;
        if (action is "bootstrap" or "recover")
        {
            row ??= villageUser is Guid id ? new VillageStaff { UserId = id, Name = args[1], PasswordHash = "", WrappedSeed = [] } : new PlatformStaff { Name = args[1], PasswordHash = "", WrappedSeed = [] };
            if (action == "bootstrap")
            {
                db.Add(row);
            }
            IssuePending(row, now, config, args[4]);
        }
        else if (action == "confirm")
        {
            if (row!.Confirmed || now >= row.ConfirmBy || !StaffAccess.TakeAttempt(row, now))
            {
                return false;
            }
            var code = StaffSecrets.ReadPrivate(args[4]);
            var step = code.Length == 6 && code.All(char.IsAsciiDigit)
                ? StaffSecrets.Verify(config, row.WrappedSeed, code, now, row.LastStep) : null;
            success = step.HasValue;
            if (success)
            {
                row.Confirmed = true;
                row.LastStep = step!.Value;
                row.Attempts = 0;
            }
        }
        else if (action == "revoke")
        {
            row!.Revoked = true;
            row.Confirmed = false;
            row.PasswordHash = "";
            row.WrappedSeed = [];
            row.AuthenticatedAt = null;
            row.SessionDigest = null;
            row.SessionEnd = null;
        }
        else
        {
            return false;
        }
        access.Record(success ? action : "confirm-refused", "operator", args[2], row, args[3], Guid.NewGuid().ToString("N"));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return success;
    }

    private static void IssuePending(StaffCredential row, DateTimeOffset now, IConfiguration config, string output)
    {
        using var key = StaffSecrets.OpenKey(config);
        var seed = KeyGeneration.GenerateRandomKey(20);
        try
        {
            var password = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
            row.WrappedSeed = key.Encrypt(seed, RSAEncryptionPadding.OaepSHA256);
            row.PasswordHash = StaffAccess.Passwords.HashPassword(row, password);
            StaffSecrets.WriteNew(output, password + "\n" + Base32Encoding.ToString(seed) + "\n");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(seed);
        }
        row.Confirmed = false;
        row.ConfirmBy = now.AddMinutes(15);
        row.LastStep = -1;
        row.AuthenticatedAt = null;
        row.SessionDigest = null;
        row.SessionEnd = null;
        row.Attempts = 0;
        row.WindowEnd = now;
    }
}
