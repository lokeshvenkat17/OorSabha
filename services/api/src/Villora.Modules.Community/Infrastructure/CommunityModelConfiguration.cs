using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Villora.Modules.Community.Domain;
namespace Villora.Modules.Community.Infrastructure;

internal sealed class ResidentConfiguration : IEntityTypeConfiguration<ResidentRelationship>
{
    public void Configure(EntityTypeBuilder<ResidentRelationship> b)
    {
        b.ToTable("residents", "community");
        b.HasKey(r => new { r.UserId, r.VillageId });
        b.Property(r => r.UserId).HasColumnName("user_id");
        b.Property(r => r.VillageId).HasColumnName("village_id");
        b.Property(r => r.RevokedAt).HasColumnName("revoked_at");
    }
}
internal sealed class VillagePreferenceConfiguration : IEntityTypeConfiguration<VillagePreference>
{
    public void Configure(EntityTypeBuilder<VillagePreference> b)
    {
        b.ToTable("village_preferences", "community");
        b.HasKey(p => p.UserId);
        b.Property(p => p.UserId).HasColumnName("user_id").ValueGeneratedNever();
        b.Property(p => p.VillageId).HasColumnName("village_id");
        b.HasOne<ResidentRelationship>().WithMany().HasForeignKey(p => new { p.UserId, p.VillageId });
    }
}
