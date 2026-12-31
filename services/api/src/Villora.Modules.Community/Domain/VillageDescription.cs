namespace Villora.Modules.Community.Domain;

public sealed class VillageDescription
{
    public Guid VillageId { get; set; }
    public long Version { get; set; }
    public required string Description { get; set; }
}
