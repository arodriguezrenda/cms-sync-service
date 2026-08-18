using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CmsSync.Infrastructure.Persistence;

public sealed class CmsWriteDbContextFactory : IDesignTimeDbContextFactory<CmsWriteDbContext>
{
    public CmsWriteDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<CmsWriteDbContext>()
            .UseSqlite("Data Source=cms-sync.db")
            .Options;

        return new CmsWriteDbContext(options);
    }
}
