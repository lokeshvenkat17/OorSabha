using Microsoft.EntityFrameworkCore;
using Villora.Modules.Community.Domain;
using Villora.Modules.Geography.Domain;
using Villora.Modules.Identity.Domain;

namespace Villora.Api.Persistence;

/// <summary>
/// The single application DbContext and migration authority (ADR 0002). Modules contribute entity
/// configurations from their own assemblies; this class owns no entities directly.
/// </summary>
public sealed class VilloraDbContext(DbContextOptions<VilloraDbContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        foreach (var (_, assembly) in ModuleCatalog.Modules)
        {
            modelBuilder.ApplyConfigurationsFromAssembly(assembly);
        }
        // Cross-module foreign keys belong to the composition root.
        var residents = modelBuilder.Entity<ResidentRelationship>();
        residents.HasOne<User>().WithMany().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Cascade);
        residents.HasOne<RevenueVillage>().WithMany().HasForeignKey(r => r.VillageId).OnDelete(DeleteBehavior.Restrict);
    }
}
