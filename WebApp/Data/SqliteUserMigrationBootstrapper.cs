using System.Data.Common;
using Microsoft.EntityFrameworkCore;

namespace WebApp.Data;

public static class SqliteUserMigrationBootstrapper
{
    private static readonly IReadOnlyDictionary<string, string[]> ExistingSchemaColumns =
        new Dictionary<string, string[]>
        {
            ["AspNetRoleClaims"] = ["Id", "RoleId", "ClaimType", "ClaimValue"],
            ["AspNetRoles"] = ["Id", "Name", "NormalizedName", "ConcurrencyStamp"],
            ["AspNetUserClaims"] = ["Id", "UserId", "ClaimType", "ClaimValue"],
            ["AspNetUserLogins"] = ["LoginProvider", "ProviderKey", "ProviderDisplayName", "UserId"],
            ["AspNetUserRoles"] = ["UserId", "RoleId"],
            ["AspNetUserTokens"] = ["UserId", "LoginProvider", "Name", "Value"],
            ["AspNetUsers"] =
            [
                "Id", "FullName", "UserName", "NormalizedUserName", "Email", "NormalizedEmail",
                "EmailConfirmed", "PasswordHash", "SecurityStamp", "ConcurrencyStamp", "PhoneNumber",
                "PhoneNumberConfirmed", "TwoFactorEnabled", "LockoutEnd", "LockoutEnabled", "AccessFailedCount"
            ]
        };

    private static readonly IReadOnlyDictionary<string, string[]> ExistingSchemaIndexes =
        new Dictionary<string, string[]>
        {
            ["AspNetRoleClaims"] = ["IX_AspNetRoleClaims_RoleId"],
            ["AspNetRoles"] = ["RoleNameIndex"],
            ["AspNetUserClaims"] = ["IX_AspNetUserClaims_UserId"],
            ["AspNetUserLogins"] = ["IX_AspNetUserLogins_UserId"],
            ["AspNetUserRoles"] = ["IX_AspNetUserRoles_RoleId"],
            ["AspNetUsers"] = ["EmailIndex", "UserNameIndex"]
        };

    public static void Apply(SqliteUserContext context)
    {
        var migrations = context.Database.GetMigrations().ToArray();
        if (migrations.Length == 0)
        {
            throw new InvalidOperationException("No SQLite migrations were found for SqliteUserContext.");
        }

        context.Database.OpenConnection();
        try
        {
            var appliedMigrations = context.Database.GetAppliedMigrations().ToArray();
            var existingTables = ReadTableNames(context.Database.GetDbConnection());

            if (existingTables.Count == 0)
            {
                context.Database.CloseConnection();
                context.Database.Migrate();
                return;
            }

            if (appliedMigrations.Length == 0)
            {
                var identityTablesExist = existingTables.Any(
                    tableName => tableName.StartsWith("AspNet", StringComparison.OrdinalIgnoreCase));

                if (identityTablesExist)
                {
                    ValidateExistingSchema(context.Database.GetDbConnection(), existingTables);
                    BaselineExistingDatabase(context, migrations[0]);
                }
                else
                {
                    context.Database.CloseConnection();
                    context.Database.Migrate();
                    return;
                }
            }
            else
            {
                ValidateExistingSchema(context.Database.GetDbConnection(), existingTables);
            }
        }
        finally
        {
            if (context.Database.GetDbConnection().State != System.Data.ConnectionState.Closed)
            {
                context.Database.CloseConnection();
            }
        }

        context.Database.Migrate();
    }

    private static HashSet<string> ReadTableNames(DbConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%';";

        using var reader = command.ExecuteReader();
        var tableNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (reader.Read())
        {
            tableNames.Add(reader.GetString(0));
        }

        return tableNames;
    }

    private static void ValidateExistingSchema(DbConnection connection, HashSet<string> existingTables)
    {
        foreach (var (tableName, requiredColumns) in ExistingSchemaColumns)
        {
            if (!existingTables.Contains(tableName))
            {
                throw new InvalidOperationException(
                    "The existing Identity SQLite database does not match the expected schema. No migration was applied.");
            }

            using var command = connection.CreateCommand();
            command.CommandText = $"PRAGMA table_info(\"{tableName}\");";

            using var reader = command.ExecuteReader();
            var actualColumns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            while (reader.Read())
            {
                actualColumns.Add(reader.GetString(1));
            }

            if (requiredColumns.Any(column => !actualColumns.Contains(column)))
            {
                throw new InvalidOperationException(
                    $"The existing Identity SQLite table '{tableName}' is missing expected columns. No migration was applied.");
            }
        }

        foreach (var (tableName, requiredIndexes) in ExistingSchemaIndexes)
        {
            using var command = connection.CreateCommand();
            command.CommandText = $"PRAGMA index_list(\"{tableName}\");";

            using var reader = command.ExecuteReader();
            var actualIndexes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            while (reader.Read())
            {
                actualIndexes.Add(reader.GetString(1));
            }

            if (requiredIndexes.Any(index => !actualIndexes.Contains(index)))
            {
                throw new InvalidOperationException(
                    $"The existing Identity SQLite table '{tableName}' is missing expected indexes. No migration was applied.");
            }
        }
    }

    private static void BaselineExistingDatabase(DbContext context, string initialMigration)
    {
        var productVersion = typeof(DbContext).Assembly.GetName().Version?.ToString(3)
            ?? throw new InvalidOperationException("Could not determine the Entity Framework Core version.");

        using var transaction = context.Database.BeginTransaction();
        context.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS "__EFMigrationsHistory" (
                "MigrationId" TEXT NOT NULL CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY,
                "ProductVersion" TEXT NOT NULL
            );
            """);
        context.Database.ExecuteSqlInterpolated(
            $"""INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES ({initialMigration}, {productVersion});""");
        transaction.Commit();
    }
}
