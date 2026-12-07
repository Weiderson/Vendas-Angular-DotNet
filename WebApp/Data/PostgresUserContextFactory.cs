using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace WebApp.Data;

public sealed class PostgresUserContextFactory : IDesignTimeDbContextFactory<PostgresUserContext>
{
    public PostgresUserContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__PostgresUsersDatabase")
            ?? "Host=localhost;Database=vendas_identity_db;Username=vendas";
        var options = new DbContextOptionsBuilder<PostgresUserContext>()
            .UseNpgsql(connectionString)
            .Options;

        return new PostgresUserContext(options);
    }
}
