namespace Villora.Modules.Community.Domain;

public sealed class ResidentRelationship
{
    public Guid UserId { get; set; }
    public Guid VillageId { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
}
public sealed class VillagePreference
{
    public Guid UserId { get; set; }
    public Guid VillageId { get; set; }
}
