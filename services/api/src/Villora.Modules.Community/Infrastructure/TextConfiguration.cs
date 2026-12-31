using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Villora.Modules.Community.Domain;
namespace Villora.Modules.Community.Infrastructure;

internal sealed class TextConfiguration : IEntityTypeConfiguration<CommunityText>
{
    public void Configure(EntityTypeBuilder<CommunityText> b)
    {
        b.ToTable("entries", "community");
        b.HasKey(x => x.Id);
        b.HasAlternateKey(x => new { x.Id, x.VillageId });
        b.HasOne<CommunityText>().WithMany().HasForeignKey(x => new { x.ParentId, x.VillageId })
            .HasPrincipalKey(x => new { x.Id, x.VillageId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ResidentRelationship>().WithMany().HasForeignKey(x => new { x.AuthorId, x.VillageId });
        b.Property(x => x.Body).HasMaxLength(2000);
        b.Property(x => x.OriginalDigest).HasMaxLength(64);
        b.HasIndex(x => new { x.AuthorId, x.RequestId }).IsUnique();
        b.HasIndex(x => new { x.AuthorId, x.CreatedAt });
        b.HasIndex(x => new { x.VillageId, x.ParentId, x.CreatedAt, x.Id }).HasFilter("\"HiddenAt\" IS NULL");
    }
}
internal sealed class AcknowledgementConfiguration : IEntityTypeConfiguration<Acknowledgement>
{
    public void Configure(EntityTypeBuilder<Acknowledgement> b)
    {
        b.ToTable("acknowledgements", "community");
        b.HasKey(x => new { x.PostId, x.UserId });
        b.HasOne<CommunityText>().WithMany().HasForeignKey(x => x.PostId);
    }
}
internal sealed class WindowConfiguration : IEntityTypeConfiguration<ParticipationWindow>
{
    public void Configure(EntityTypeBuilder<ParticipationWindow> b)
    {
        b.ToTable("participation_windows", "community");
        b.HasKey(x => x.UserId);
    }
}
