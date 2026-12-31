namespace Villora.Modules.Administration.Domain;
/// <summary>Explicit override for one owner-approved LGD village. Missing rows retain configuration compatibility.</summary>
public sealed class CommunityLifecycle
{
    public const string Draft = "draft";
    public const string Unpublished = "active-unpublished";
    public const string Public = "active-public";
    public const string Suspended = "suspended";
    public Guid VillageId { get; init; }
    public required string State { get; set; }
    public long Version { get; set; }
    public static bool CanTransition(string current, string next) => (current, next) switch
    {
        (Draft or Suspended, Unpublished) => true,
        (Unpublished, Public or Draft or Suspended) => true,
        (Public, Unpublished or Suspended) => true,
        _ => false,
    };
}
