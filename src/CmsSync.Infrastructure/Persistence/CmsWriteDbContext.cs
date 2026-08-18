using CmsSync.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace CmsSync.Infrastructure.Persistence;

public sealed class CmsWriteDbContext(DbContextOptions<CmsWriteDbContext> options) : DbContext(options)
{
    public DbSet<ContentEntity> ContentEntities => Set<ContentEntity>();

    public DbSet<ContentRevision> ContentRevisions => Set<ContentRevision>();

    public DbSet<CmsEventRecord> CmsEventRecords => Set<CmsEventRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ConfigureCmsModel();
    }
}
