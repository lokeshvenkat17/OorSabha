using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Villora.Modules.Administration.Domain;
namespace Villora.Modules.Administration.Infrastructure;

internal sealed class VillageAdminConfiguration : IEntityTypeConfiguration<VillageAdmin>
{
    public void Configure(EntityTypeBuilder<VillageAdmin> b)
    {
        b.ToTable("village_admins", "administration");
        b.HasKey(x => new { x.VillageId, x.UserId });
    }
}
internal sealed class VillageAdminChangeConfiguration : IEntityTypeConfiguration<VillageAdminChange>
{
    public void Configure(EntityTypeBuilder<VillageAdminChange> b)
    {
        b.ToTable("village_admin_changes", "administration");
        b.HasKey(x => new { x.VillageId, x.Version });
        b.HasIndex(x => new { x.Actor, x.RequestId }).IsUnique();
        b.Property(x => x.Actor).HasMaxLength(64);
        b.Property(x => x.Reason).HasMaxLength(64);
        b.Property(x => x.CorrelationId).HasMaxLength(64);
    }
}
