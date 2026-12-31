using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Villora.Modules.Community.Domain;
namespace Villora.Modules.Community.Infrastructure;

internal sealed class VillageDescriptionConfiguration : IEntityTypeConfiguration<VillageDescription>
{
    public void Configure(EntityTypeBuilder<VillageDescription> b)
    {
        b.ToTable("village_descriptions", "community");
        b.HasKey(x => x.VillageId);
        b.Property(x => x.VillageId).ValueGeneratedNever();
        b.Property(x => x.Description).HasMaxLength(2000);
    }
}
