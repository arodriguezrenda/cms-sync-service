using CmsSync.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace CmsSync.Infrastructure.Persistence;

internal static class CmsModelConfiguration
{
    public static void ConfigureCmsModel(this ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ContentEntity>(entity =>
        {
            entity.ToTable("ContentEntities");
            entity.HasKey(content => content.Id);
            entity.Property(content => content.Id).HasMaxLength(200).ValueGeneratedNever();
            entity.Property(content => content.LatestPublishedPayloadJson).HasColumnType("TEXT");
            entity.HasIndex(content => new { content.IsCmsPublished, content.IsLocallyDisabled });

            entity.HasMany(content => content.Revisions)
                .WithOne(revision => revision.Entity)
                .HasForeignKey(revision => revision.EntityId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ContentRevision>(entity =>
        {
            entity.ToTable("ContentRevisions");
            entity.HasKey(revision => new { revision.EntityId, revision.Version });
            entity.Property(revision => revision.EntityId).HasMaxLength(200);
            entity.Property(revision => revision.PayloadJson).HasColumnType("TEXT");
        });

        modelBuilder.Entity<CmsEventRecord>(entity =>
        {
            entity.ToTable("CmsEventRecords");
            entity.HasKey(record => record.Id);
            entity.Property(record => record.Fingerprint).HasMaxLength(64);
            entity.Property(record => record.EntityId).HasMaxLength(200);
            entity.Property(record => record.Type).HasConversion<string>().HasMaxLength(20);
            entity.Property(record => record.Outcome).HasConversion<string>().HasMaxLength(20);
            entity.Property(record => record.OccurredAt).HasConversion<long>();
            entity.HasIndex(record => record.Fingerprint).IsUnique();
            entity.HasIndex(record => new { record.EntityId, record.OccurredAt });
        });
    }
}
