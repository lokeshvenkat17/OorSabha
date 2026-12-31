namespace Villora.Modules.Community.Domain;
/// <summary>A null parent denotes a post. Comments inherit their post's village.</summary>
public sealed class CommunityText
{
    public Guid Id { get; set; }
    public Guid VillageId { get; set; }
    public Guid? ParentId { get; set; }
    public Guid AuthorId { get; set; }
    public Guid RequestId { get; set; }
    public required string OriginalDigest { get; set; }
    public required string Body { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? EditedAt { get; set; }
    public DateTimeOffset? HiddenAt { get; set; }
}
public sealed class Acknowledgement
{
    public Guid PostId { get; set; }
    public Guid UserId { get; set; }
}
/// <summary>One reusable quota row per participant, regardless of write volume.</summary>
public sealed class ParticipationWindow
{
    public Guid UserId { get; set; }
    public DateTimeOffset Until { get; set; }
    public int Used { get; set; }
}
