using Microsoft.EntityFrameworkCore;

namespace WebApp.Data;

public sealed class SqliteUserContext : UserContext
{
    public SqliteUserContext(DbContextOptions<SqliteUserContext> options)
        : base(options)
    {
    }
}
