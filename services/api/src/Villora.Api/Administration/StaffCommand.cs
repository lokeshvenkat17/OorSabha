using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using OtpNet;
using Villora.Api.Identity;
using Villora.Api.Persistence;
using Villora.Modules.Administration.Domain;
using Villora.Modules.Identity.Application;

namespace Villora.Api.Administration;

internal static class StaffCommand
{
    internal static async Task<int> RunAsync(string[] args)
    {
        try
        {
            if (args.Length is not (4 or 5) || args[0] is not ("bootstrap" or "confirm" or "recover" or "revoke")
                || (args[0] == "revoke") != (args.Length == 4) || !args[1..4].All(IsIdentifier))
            {
                return 2;
            }
            var builder = Host.CreateApplicationBuilder(Array.Empty<string>());
            builder.Logging.ClearProviders();
            builder.Services.AddVilloraPersistence(builder.Configuration);
            builder.Services.AddSingleton(TimeProvider.System);
            builder.Services.AddScoped<ISecurityEventRecorder, DbSecurityEventRecorder>();
            builder.Services.AddScoped<StaffAccess>();
            using var host = builder.Build();
            using var scope = host.Services.CreateScope();
            return await ExecuteAsync(scope.ServiceProvider, args, CancellationToken.None) ? 0 : 1;
        }
        catch (Exception)
        {
            // Never emit exception messages, paths, operator input or credential material.
            await Console.Error.WriteLineAsync("Staff operation failed. Check configuration, database and private files.");
            return 1;
        }
    }

    private static bool IsIdentifier(string s) => s.Length is > 0 and <= 64 && char.IsAsciiLetterOrDigit(s[0])
        && s.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.');

    internal static async Task<bool> ExecuteAsync(IServiceProvider services, string[] args, CancellationToken ct)
    {
        var db = services.GetRequiredService<VilloraDbContext>();
        var access = services.GetRequiredService<StaffAccess>();
        var config = services.GetRequiredService<IConfiguration>();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var action = args[0];
        if (action == "bootstrap")
        {
            // An empty table has no row to lock. Serialize first use across operator processes.
            await db.Database.ExecuteSqlRawAsync("LOCK TABLE administration.platform_staff IN SHARE ROW EXCLUSIVE MODE", ct);
        }
        var row = await access.LockAsync(ct);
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
            row ??= new PlatformStaff { Name = args[1], PasswordHash = "", WrappedSeed = [] };
            if (action == "bootstrap")
            {
                db.Add(row);
            }
            using var key = StaffSecrets.OpenKey(config);
            var seed = KeyGeneration.GenerateRandomKey(20);
            var password = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
            row.WrappedSeed = key.Encrypt(seed, RSAEncryptionPadding.OaepSHA256);
            row.PasswordHash = StaffAccess.Passwords.HashPassword(row, password);
            StaffSecrets.WriteNew(args[4], password + "\n" + Base32Encoding.ToString(seed) + "\n");
            CryptographicOperations.ZeroMemory(seed);
            row.Confirmed = false;
            row.ConfirmBy = now.AddMinutes(15);
            row.LastStep = -1;
            row.SessionDigest = null;
            row.SessionEnd = null;
            row.Attempts = 0;
            row.WindowEnd = now;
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
        else
        {
            row!.Revoked = true;
            row.Confirmed = false;
            row.PasswordHash = "";
            row.WrappedSeed = [];
            row.SessionDigest = null;
            row.SessionEnd = null;
        }
        access.Record(success ? action : "confirm-refused", "operator", args[2], row, args[3], Guid.NewGuid().ToString("N"));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return success;
    }
}
