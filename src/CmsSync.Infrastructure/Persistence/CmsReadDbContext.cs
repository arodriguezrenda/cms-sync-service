using CmsSync.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace CmsSync.Infrastructure.Persistence;

public sealed class CmsReadDbContext(DbContextOptions<CmsReadDbContext> options) : DbContext(options)
{
    public DbSet<ContentEntity> ContentEntities => Set<ContentEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ConfigureCmsModel();
    }

    public override int SaveChanges()
    {
        throw new NotSupportedException("The read database context cannot persist changes.");
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        throw new NotSupportedException("The read database context cannot persist changes.");
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        throw new NotSupportedException("The read database context cannot persist changes.");
    }

    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        throw new NotSupportedException("The read database context cannot persist changes.");
    }
}
