namespace Villora.Modules.Administration.Domain;
/// <summary>Current assignments only. Removal never deletes the append-only change record.</summary>
public sealed class VillageAdmin
{
    public Guid VillageId { get; init; }
    public Guid UserId { get; init; }
}
public sealed class VillageAdminChange
{
    public Guid VillageId { get; init; }
    public long Version { get; init; }
    public Guid? Added { get; init; }
    public Guid? Removed { get; init; }
    public required string Actor { get; init; }
    public Guid RequestId { get; init; }
    public required string Reason { get; init; }
    public required string CorrelationId { get; init; }
    public DateTimeOffset At { get; init; }
}
