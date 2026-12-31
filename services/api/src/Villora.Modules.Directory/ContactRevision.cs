using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
namespace Villora.Modules.Directory;

public sealed class ContactRevision
{
    public Guid VillageId { get; init; }
    public Guid ContactId { get; init; }
    public long Revision { get; init; }
    public long Version { get; set; }
    public required string Category { get; init; }
    public required string Institution { get; init; }
    public required string OfficeLandline { get; init; }
    public required string SourceUrl { get; init; }
    public required string PublicationBasis { get; init; }
    public DateTimeOffset NextReviewAt { get; init; }
    public DateTimeOffset ExpiresAt { get; init; }
    public Guid Author { get; init; }
    public Guid? Reviewer { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
    public string State { get; set; } = "draft";
}
internal sealed class ContactConfiguration : IEntityTypeConfiguration<ContactRevision>
{
    public void Configure(EntityTypeBuilder<ContactRevision> b)
    {
        b.ToTable("contact_revisions", "directory");
        b.HasKey(x => new { x.VillageId, x.ContactId, x.Revision });
        b.HasIndex(x => new { x.VillageId, x.ContactId }).IsUnique().HasFilter("\"State\" = 'published'");
        b.Property(x => x.Category).HasMaxLength(32);
        b.Property(x => x.Institution).HasMaxLength(120);
        b.Property(x => x.OfficeLandline).HasMaxLength(16);
        b.Property(x => x.SourceUrl).HasMaxLength(256);
        b.Property(x => x.PublicationBasis).HasMaxLength(40);
        b.Property(x => x.State).HasMaxLength(16);
    }
}
