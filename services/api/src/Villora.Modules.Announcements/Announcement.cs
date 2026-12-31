using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
namespace Villora.Modules.Announcements;

public sealed class Announcement
{
    public Guid Id { get; init; }
    public Guid VillageId { get; init; }
    public Guid AuthorId { get; init; }
    public Guid RequestId { get; init; }
    public required string OriginalDigest { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public string Status { get; set; } = "draft";
    public int Version { get; set; } = 1;
    public required string Language { get; set; }
    public required string Title { get; set; }
    public required string Body { get; set; }
    public DateTimeOffset? EffectiveAt { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }
    public string? RejectionReason { get; set; }
}
public sealed class AnnouncementRelease
{
    public Guid AnnouncementId { get; init; }
    public Guid PublisherId { get; init; }
    public DateTimeOffset PublishedAt { get; init; }
}
internal sealed class AnnouncementMapping : IEntityTypeConfiguration<Announcement>
{
    public void Configure(EntityTypeBuilder<Announcement> b)
    {
        b.ToTable("submissions", "announcements", t =>
        {
            t.HasCheckConstraint("ck_announcement_state", "\"Status\" IN ('draft','submitted','approved','rejected','published','cancelled','archived') AND \"Version\" > 0");
            t.HasCheckConstraint("ck_announcement_window", "\"ExpiresAt\" IS NULL OR \"EffectiveAt\" IS NULL OR \"ExpiresAt\" > \"EffectiveAt\"");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.Version).IsConcurrencyToken();
        b.Property(x => x.Language).HasMaxLength(8);
        b.Property(x => x.Title).HasMaxLength(160);
        b.Property(x => x.Body).HasMaxLength(2000);
        b.Property(x => x.Status).HasMaxLength(12);
        b.Property(x => x.RejectionReason).HasMaxLength(64);
        b.Property(x => x.OriginalDigest).HasMaxLength(64);
        b.HasIndex(x => new { x.AuthorId, x.RequestId }).IsUnique();
        b.HasIndex(x => new { x.VillageId, x.AuthorId, x.CreatedAt, x.Id });
        b.HasIndex(x => new { x.VillageId, x.Status, x.CreatedAt, x.Id });
    }
}
internal sealed class ReleaseMapping : IEntityTypeConfiguration<AnnouncementRelease>
{
    public void Configure(EntityTypeBuilder<AnnouncementRelease> b)
    {
        b.ToTable("releases", "announcements");
        b.HasKey(x => x.AnnouncementId);
        b.HasOne<Announcement>().WithOne().HasForeignKey<AnnouncementRelease>(x => x.AnnouncementId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.PublishedAt, x.AnnouncementId });
    }
}
