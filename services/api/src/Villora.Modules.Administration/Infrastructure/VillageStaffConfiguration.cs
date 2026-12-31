using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Villora.Modules.Administration.Domain;
namespace Villora.Modules.Administration.Infrastructure;

internal sealed class VillageStaffConfiguration : IEntityTypeConfiguration<VillageStaff>
{
    public void Configure(EntityTypeBuilder<VillageStaff> b)
    {
        b.ToTable("village_staff", "administration");
        b.HasKey(x => x.UserId);
        b.Property(x => x.UserId).ValueGeneratedNever();
        b.Property(x => x.Name).HasMaxLength(64);
        b.HasIndex(x => x.Name).IsUnique();
        b.Property(x => x.SessionDigest).HasMaxLength(64);
        b.HasIndex(x => x.SessionDigest).IsUnique();
    }
}
