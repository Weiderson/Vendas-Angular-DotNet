using Microsoft.EntityFrameworkCore;

namespace WebApp.Data;

public sealed class PostgresUserContext : UserContext
{
    public PostgresUserContext(DbContextOptions<PostgresUserContext> options)
        : base(options)
    {
    }
}
