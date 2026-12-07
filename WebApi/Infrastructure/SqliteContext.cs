using Microsoft.EntityFrameworkCore;
using WebApi.infrastructure;

namespace WebApi.Infrastructure;

public sealed class SqliteContext : Context
{
    public SqliteContext(DbContextOptions<SqliteContext> options)
        : base(options)
    {
    }
}
