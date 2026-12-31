using Microsoft.EntityFrameworkCore;
using Villora.Modules.Administration.Domain;
using Villora.Modules.Community.Domain;
using Villora.Modules.Geography.Domain;
using Villora.Modules.Identity.Domain;
using Villora.Modules.Moderation;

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
        modelBuilder.Entity<CommunityLifecycle>().HasOne<RevenueVillage>().WithMany().HasForeignKey(x => x.VillageId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<VillageStaff>().HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<VillageDescription>().HasOne<RevenueVillage>().WithMany().HasForeignKey(x => x.VillageId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<Villora.Modules.Directory.ContactRevision>().HasOne<RevenueVillage>().WithMany().HasForeignKey(x => x.VillageId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<Acknowledgement>().HasOne<User>().WithMany().HasForeignKey(x => x.UserId);
        modelBuilder.Entity<ParticipationWindow>().HasOne<User>().WithMany().HasForeignKey(x => x.UserId);
        modelBuilder.Entity<Villora.Modules.Announcements.Announcement>().HasOne<ResidentRelationship>().WithMany().HasForeignKey(x => new { x.AuthorId, x.VillageId }).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<Villora.Modules.Announcements.AnnouncementRelease>().HasOne<User>().WithMany().HasForeignKey(x => x.PublisherId).OnDelete(DeleteBehavior.Restrict);
        var report = modelBuilder.Entity<TextReport>();
        report.ToTable("text_reports", "moderation");
        report.HasKey(x => x.Id);
        report.Property(x => x.Category).HasMaxLength(24);
        report.Property(x => x.Decision).HasMaxLength(12);
        report.Property(x => x.Ticket).HasMaxLength(64);
        report.HasOne<CommunityText>().WithMany().HasForeignKey(x => new { x.TargetId, x.VillageId }).HasPrincipalKey(x => new { x.Id, x.VillageId });
        report.HasOne<ResidentRelationship>().WithMany().HasForeignKey(x => new { x.ReporterId, x.VillageId }).OnDelete(DeleteBehavior.Restrict);
        report.HasIndex(x => new { x.ReporterId, x.RequestId }).IsUnique();
        report.HasIndex(x => new { x.ReporterId, x.TargetId }).IsUnique().HasFilter("\"Decision\" IS NULL");
        report.HasIndex(x => new { x.VillageId, x.CreatedAt, x.Id }).HasFilter("\"Decision\" IS NULL");
        var admins = modelBuilder.Entity<VillageAdmin>();
        admins.HasOne<User>().WithMany().HasForeignKey(a => a.UserId).OnDelete(DeleteBehavior.Restrict);
        admins.HasOne<RevenueVillage>().WithMany().HasForeignKey(a => a.VillageId).OnDelete(DeleteBehavior.Restrict);
        var residents = modelBuilder.Entity<ResidentRelationship>();
        residents.HasOne<User>().WithMany().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Cascade);
        residents.HasOne<RevenueVillage>().WithMany().HasForeignKey(r => r.VillageId).OnDelete(DeleteBehavior.Restrict);
    }
}
