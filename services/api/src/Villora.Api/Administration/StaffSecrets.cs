using System.Security.Cryptography;
using System.Text;
using OtpNet;

namespace Villora.Api.Administration;

internal static class StaffSecrets
{
    private static void RequirePrivateDirectory(string path)
    {
        var parent = Path.GetDirectoryName(path);
        if (OperatingSystem.IsWindows() || !Path.IsPathFullyQualified(path) || parent is null
            || File.GetAttributes(parent).HasFlag(FileAttributes.ReparsePoint)
            || (File.GetUnixFileMode(parent) & ~(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute)) != 0)
        {
            throw new InvalidOperationException("Use a private operator directory.");
        }
    }

    // Files must live in an operator-controlled directory. Refuse links and legacy permissive modes.
    internal static string ReadPrivate(string path)
    {
        RequirePrivateDirectory(path);
        if (OperatingSystem.IsWindows() || File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)
            || (File.GetUnixFileMode(path) & ~(UnixFileMode.UserRead | UnixFileMode.UserWrite)) != 0
            || new FileInfo(path).Length is < 1 or > 16384)
        {
            throw new InvalidOperationException("Private file required.");
        }
        return File.ReadAllText(path).Trim();
    }

    internal static void WriteNew(string path, string contents)
    {
        RequirePrivateDirectory(path);
        if (OperatingSystem.IsWindows())
        {
            throw new InvalidOperationException("Private file required.");
        }
        using var stream = new FileStream(path, new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
            Share = FileShare.None,
            UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite,
        });
        stream.Write(Encoding.UTF8.GetBytes(contents));
        stream.Flush(true);
    }

    internal static RSA OpenKey(IConfiguration config)
    {
        var key = RSA.Create();
        try
        {
            var pem = ReadPrivate(config["Staff:KeyFile"] ?? "");
            if (!pem.StartsWith("-----BEGIN PRIVATE KEY-----", StringComparison.Ordinal))
            {
                throw new CryptographicException("PKCS#8 private key required.");
            }
            key.ImportFromPem(pem);
            if (key.KeySize < 3072)
            {
                throw new CryptographicException("Staff key too small.");
            }
            return key;
        }
        catch
        {
            key.Dispose();
            throw;
        }
    }

    internal static long? Verify(IConfiguration config, byte[] ciphertext, string code, DateTimeOffset now, long last)
    {
        using var key = OpenKey(config);
        var seed = key.Decrypt(ciphertext, RSAEncryptionPadding.OaepSHA256);
        try
        {
            return new Totp(seed).VerifyTotp(now.UtcDateTime, code, out var step, VerificationWindow.RfcSpecifiedNetworkDelay)
                && step > last ? step : null;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(seed);
        }
    }
}
