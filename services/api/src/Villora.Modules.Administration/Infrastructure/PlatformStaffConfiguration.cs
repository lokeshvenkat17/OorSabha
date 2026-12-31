using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Villora.Modules.Administration.Domain;

namespace Villora.Modules.Administration.Infrastructure;

internal sealed class PlatformStaffConfiguration : IEntityTypeConfiguration<PlatformStaff>
{
    public void Configure(EntityTypeBuilder<PlatformStaff> b)
    {
        b.ToTable("platform_staff", "administration", t => t.HasCheckConstraint("first_platform_slot", "\"Slot\" = 1"));
        b.HasKey(x => x.Slot);
        b.Property(x => x.Slot).ValueGeneratedNever();
        b.Property(x => x.Name).HasMaxLength(64);
        b.Property(x => x.SessionDigest).HasMaxLength(64);
    }
}
