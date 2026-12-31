using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Villora.Api.Persistence;
using Villora.Modules.Administration.Domain;
using Villora.Modules.Audit.Domain;

namespace Villora.Api.Administration;

internal static partial class StaffCommand
{
    private const string SuccessionAction = "OorSabha.PlatformAdmin.succeed.v1";
    private const string PinsPath = "/etc/oorsabha/platform-succession.pins";
    internal sealed record SuccessionPins(string Deployment, string Operator, string Approver, string OperatorSpki, string ApproverSpki);

    private static bool SamePerson(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);

    private static bool ValidSuccessionArgs(string[] args) => args.Length == 5 && (args[0] switch
    {
        "succession-request" => args[1..4].All(IsIdentifier) && !SamePerson(args[1], args[2]) && Path.IsPathFullyQualified(args[4]),
        "succeed" => args[1..].All(Path.IsPathFullyQualified),
        _ => false,
    });

    private static SuccessionPins LoadSuccessionPins()
    {
        // The release custodian owns this fixed Linux path and all ancestors. Never resolve it via CLI/env/config.
        if (!OperatingSystem.IsLinux())
        {
            throw new PlatformNotSupportedException();
        }
        RequireTrustedAncestors(PinsPath);
        if (File.GetAttributes(PinsPath).HasFlag(FileAttributes.ReparsePoint) || File.GetUnixFileMode(PinsPath)
            != (UnixFileMode.UserRead | UnixFileMode.GroupRead | UnixFileMode.OtherRead)
            || new FileInfo(PinsPath).Length is < 1 or > 16384)
        {
            throw new InvalidDataException();
        }
        var lines = File.ReadAllLines(PinsPath);
        return lines.Length == 5 ? new(lines[0], lines[1], lines[2], lines[3], lines[4]) : throw new InvalidDataException();
    }

    private static RSA OpenPin(string encoded)
    {
        var key = RSA.Create();
        try
        {
            var bytes = Convert.FromBase64String(encoded);
            key.ImportSubjectPublicKeyInfo(bytes, out var read);
            return read == bytes.Length && key.KeySize is >= 3072 and <= 8192 ? key : throw new InvalidDataException();
        }
        catch
        {
            key.Dispose();
            throw;
        }
    }

    private static void RequireTrustedAncestors(string file)
    {
        if (OperatingSystem.IsWindows() || Path.GetFullPath(file) != file)
        {
            throw new InvalidOperationException("Canonical Unix path required.");
        }
        for (var dir = Path.GetDirectoryName(file); dir is not null; dir = Path.GetDirectoryName(dir))
        {
            if (File.GetAttributes(dir).HasFlag(FileAttributes.ReparsePoint)
                || (File.GetUnixFileMode(dir) & (UnixFileMode.GroupWrite | UnixFileMode.OtherWrite)) != 0)
            {
                throw new InvalidOperationException("Trusted path required.");
            }
        }
    }

    private static byte[] ReadPrivateBytes(string path)
    {
        var parent = Path.GetDirectoryName(path)!;
        if (OperatingSystem.IsWindows() || File.GetUnixFileMode(parent) != (UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute)
            || File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)
            || File.GetUnixFileMode(path) is not (UnixFileMode.UserRead or (UnixFileMode.UserRead | UnixFileMode.UserWrite))
            || new FileInfo(path).Length is < 1 or > 16384)
        {
            throw new InvalidOperationException("Private manifest required.");
        }
        using var stream = File.OpenRead(path);
        if (stream.Length is < 1 or > 16384)
        {
            throw new InvalidDataException();
        }
        var bytes = new byte[(int)stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    private static bool VerifyFile(RSA key, byte[] payload, string file) => key.VerifyData(payload,
        Convert.FromBase64String(Encoding.ASCII.GetString(ReadPrivateBytes(file))), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);

    internal static async Task<bool> SuccessionAsync(IServiceProvider services, string[] args, SuccessionPins pins, CancellationToken ct)
    {
        if (!ValidSuccessionArgs(args) || !IsIdentifier(pins.Deployment) || !IsIdentifier(pins.Operator)
            || !IsIdentifier(pins.Approver) || SamePerson(pins.Operator, pins.Approver))
        {
            return false;
        }
        using var operatorKey = OpenPin(pins.OperatorSpki);
        using var approverKey = OpenPin(pins.ApproverSpki);
        if (operatorKey.ExportParameters(false).Modulus!.SequenceEqual(approverKey.ExportParameters(false).Modulus!))
        {
            return false;
        }
        var prepare = args[0] == "succession-request";
        foreach (var path in args[(prepare ? 4 : 1)..])
        {
            RequireTrustedAncestors(path);
        }
        string[] fields = [];
        if (!prepare)
        {
            var bytes = ReadPrivateBytes(args[1]);
            if (bytes.Any(b => b is < 32 or > 126))
            {
                return false;
            }
            fields = Encoding.ASCII.GetString(bytes).Split(' ');
            if (fields.Length != 12 || fields[0] != SuccessionAction || fields[1] != pins.Deployment || fields[2] != pins.Operator
                || fields[3] != pins.Approver || !fields[7..10].All(IsIdentifier) || !Guid.TryParseExact(fields[10], "N", out _))
            {
                return false;
            }
            if (!VerifyFile(operatorKey, bytes, args[2]) || !VerifyFile(approverKey, bytes, args[3]))
            {
                return false;
            }
        }
        var outgoing = prepare ? args[1] : fields[7];
        var incoming = prepare ? args[2] : fields[8];
        var ticket = prepare ? args[3] : fields[9];
        if (SamePerson(outgoing, incoming) || SamePerson(pins.Approver, outgoing) || SamePerson(pins.Approver, incoming))
        {
            return false;
        }

        var db = services.GetRequiredService<VilloraDbContext>();
        var access = services.GetRequiredService<StaffAccess>();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var row = await access.LockAsync(ct);
        if (row is not { Slot: 1 } || row.Name != outgoing)
        {
            return false;
        }
        var events = db.Set<SecurityEvent>().Where(e => e.TargetType == StaffAccess.Role);
        // Bootstrap receipt distinguishes unrelated databases. Epoch prevents accepting xmin again after wraparound.
        var installation = await events.Where(e => e.Action == "staff.bootstrap").Select(e => e.Id).SingleAsync(ct);
        var version = await db.Database.SqlQueryRaw<string>("""
            SELECT concat(div(pg_current_xact_id()::text::numeric, 4294967296), '.', xmin::text) AS "Value"
            FROM administration.platform_staff WHERE "Slot" = 1
            """).SingleAsync(ct);
        var state = row.Revoked ? "revoked" : row.Confirmed ? "confirmed" : "pending";
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow();
        if (prepare)
        {
            var manifest = string.Join(' ', SuccessionAction, pins.Deployment, pins.Operator, pins.Approver, installation.ToString("N"),
                version, state, outgoing, incoming, ticket, Guid.NewGuid().ToString("N"), now.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture));
            StaffSecrets.WriteNew(args[4], manifest);
            return true; // Read-only transaction releases the row lock on disposal.
        }
        var nonce = fields[10];
        if (fields[4] != installation.ToString("N") || fields[5] != version || fields[6] != state
            || !long.TryParse(fields[11], NumberStyles.None, CultureInfo.InvariantCulture, out var issued)
            || issued > now.ToUnixTimeSeconds() || issued <= now.AddMinutes(-10).ToUnixTimeSeconds()
            || await events.AnyAsync(e => e.Action == "staff.succeed" && e.CorrelationId == nonce, ct))
        {
            return false;
        }
        access.Record("succession-approved", "approver", pins.Approver, row, ticket, nonce);
        row.Name = incoming;
        row.Revoked = false;
        IssuePending(row, now, services.GetRequiredService<IConfiguration>(), args[4]);
        access.Record("succeed", "operator", pins.Operator, row, ticket, nonce);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return true;
    }
}
