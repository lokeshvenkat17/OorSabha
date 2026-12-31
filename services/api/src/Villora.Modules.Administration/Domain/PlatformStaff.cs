namespace Villora.Modules.Administration.Domain;

/// <summary>The first platform assignment. The slot survives revocation; bootstrap cannot reopen it.</summary>
public sealed class PlatformStaff : StaffCredential
{
    public int Slot { get; set; } = 1;
}
public sealed class VillageStaff : StaffCredential
{
    public Guid UserId { get; set; }
}
// Shared factor and session state; each concrete role has an independent table and primary key.
public abstract class StaffCredential
{
    public required string Name { get; set; }
    public required string PasswordHash { get; set; }
    public required byte[] WrappedSeed { get; set; }
    public bool Confirmed { get; set; }
    public bool Revoked { get; set; }
    public DateTimeOffset ConfirmBy { get; set; }
    public long LastStep { get; set; } = -1;
    public int Attempts { get; set; }
    public DateTimeOffset WindowEnd { get; set; }
    public DateTimeOffset? AuthenticatedAt { get; set; }
    public string? SessionDigest { get; set; }
    public DateTimeOffset? SessionEnd { get; set; }
}
