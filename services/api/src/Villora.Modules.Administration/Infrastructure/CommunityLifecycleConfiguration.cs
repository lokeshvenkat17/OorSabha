using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Villora.Modules.Administration.Domain;
namespace Villora.Modules.Administration.Infrastructure;

internal sealed class CommunityLifecycleConfiguration : IEntityTypeConfiguration<CommunityLifecycle>
{
    public void Configure(EntityTypeBuilder<CommunityLifecycle> b)
    {
        b.ToTable("community_lifecycle", "administration", table =>
        {
            table.HasCheckConstraint("ck_lifecycle_state", "\"State\" IN ('draft','active-unpublished','active-public','suspended')");
            table.HasCheckConstraint("ck_lifecycle_version", "\"Version\" > 0");
        });
        b.HasKey(x => x.VillageId);
        b.Property(x => x.VillageId).ValueGeneratedNever();
        b.Property(x => x.State).HasMaxLength(20);
        b.Property(x => x.Version).IsConcurrencyToken();
    }
}
