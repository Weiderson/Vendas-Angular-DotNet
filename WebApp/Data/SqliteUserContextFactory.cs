using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace WebApp.Data;

public sealed class SqliteUserContextFactory : IDesignTimeDbContextFactory<SqliteUserContext>
{
    public SqliteUserContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<SqliteUserContext>()
            .UseSqlite("Data Source=:memory:")
            .Options;

        return new SqliteUserContext(options);
    }
}
