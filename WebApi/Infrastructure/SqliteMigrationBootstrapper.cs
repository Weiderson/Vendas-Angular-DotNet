using System.Data.Common;
using Microsoft.EntityFrameworkCore;

namespace WebApi.Infrastructure;

public static class SqliteMigrationBootstrapper
{
    private static readonly IReadOnlyDictionary<string, string[]> ExistingSchemaColumns =
        new Dictionary<string, string[]>
        {
            ["Fotos"] = ["Id", "VendedorId", "NomeArquivo", "TipoArquivo", "ConteudoArquivo", "DtInclusao", "DtExclusao"],
            ["Projecoes"] = ["Id", "Ano", "Valor", "DtInclusao", "DtAlteracao", "DtExclusao"],
            ["Vendas"] = ["Id", "VendedorId", "Descricao", "Valor", "DtInclusao", "DtAlteracao", "DtExclusao"],
            ["Vendedores"] = ["Id", "NomeCompleto", "DocumentoTipo", "DocumentoNumero", "Telefone", "Relacionamento", "Situacao", "Email", "DtInclusao", "DtAlteracao", "DtExclusao"]
        };

    public static void Apply(SqliteContext context)
    {
        var migrations = context.Database.GetMigrations().ToArray();
        if (migrations.Length == 0)
        {
            throw new InvalidOperationException("No SQLite migrations were found for SqliteContext.");
        }

        context.Database.OpenConnection();
        try
        {
            var appliedMigrations = context.Database.GetAppliedMigrations().ToArray();
            var existingTables = ReadBusinessTableNames(context.Database.GetDbConnection());
            if (appliedMigrations.Length == 0 && existingTables.Count > 0)
                ValidateExistingSchema(context.Database.GetDbConnection(), existingTables);

            if (existingTables.Contains("Projecoes")
                && !appliedMigrations.Contains("20261202193000_UniqueProjecaoAno"))
            {
                using var command = context.Database.GetDbConnection().CreateCommand();
                command.CommandText = """
                    SELECT 1 FROM "Projecoes"
                    GROUP BY "Ano" HAVING COUNT(*) > 1 LIMIT 1;
                    """;
                if (command.ExecuteScalar() != null)
                    throw new InvalidOperationException(
                        "Há metas duplicadas por ano. Faça um backup e revise as duplicatas antes de iniciar a API.");
            }
            if (existingTables.Contains("Fotos") && existingTables.Contains("Vendas")
                && existingTables.Contains("Vendedores")
                && !appliedMigrations.Contains("20261204120000_VinculosVendedor"))
            {
                ValidateRelationshipMigration(context.Database.GetDbConnection());
            }
            if (appliedMigrations.Length == 0)
            {
                if (existingTables.Count > 0)
                {
                    BaselineExistingDatabase(context, migrations[0]);
                }
            }
        }
        finally
        {
            context.Database.CloseConnection();
        }

        context.Database.Migrate();
        NormalizeSellerSituations(context);
    }

    private static void ValidateRelationshipMigration(DbConnection connection)
    {
            using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT 1 WHERE
                    EXISTS (SELECT 1 FROM "Fotos" f LEFT JOIN "Vendedores" v ON v."Id" = f."VendedorId" WHERE v."Id" IS NULL)
                    OR EXISTS (SELECT 1 FROM "Vendas" s LEFT JOIN "Vendedores" v ON v."Id" = s."VendedorId" WHERE v."Id" IS NULL)
                    OR EXISTS (SELECT 1 FROM "Fotos" GROUP BY "VendedorId" HAVING COUNT(*) > 1)
                    OR EXISTS (SELECT 1 FROM sqlite_master WHERE tbl_name IN ('Fotos', 'Vendas')
                               AND type IN ('index', 'trigger') AND sql IS NOT NULL);
                """;
            if (command.ExecuteScalar() != null)
                throw new InvalidOperationException(
                    "A migração de vínculos exige revisão: há registros órfãos, fotos duplicadas ou índices/gatilhos personalizados. Faça backup e revise o banco antes de iniciar.");

            foreach (var table in new[] { "Fotos", "Vendas" })
            {
                using var columnsCommand = connection.CreateCommand();
                columnsCommand.CommandText = $"PRAGMA table_info(\"{table}\");";
                using var reader = columnsCommand.ExecuteReader();
                var columns = new List<string>();
                while (reader.Read())
                    columns.Add(reader.GetString(1));
                if (!columns.SequenceEqual(ExistingSchemaColumns[table], StringComparer.OrdinalIgnoreCase))
                    throw new InvalidOperationException(
                        $"A tabela '{table}' possui um esquema diferente do esperado. Faça backup e revise antes de iniciar.");
            }
    }

    private static void NormalizeSellerSituations(SqliteContext context)
    {
        var utcNow = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'");

        context.Database.ExecuteSqlInterpolated(
            $"""
            UPDATE "Vendedores"
            SET "Situacao" = 'Ativo',
                "DtAlteracao" = {utcNow}
            WHERE LOWER(TRIM("Situacao")) = 'ativo'
              AND "Situacao" != 'Ativo';
            """);

        context.Database.ExecuteSqlInterpolated(
            $"""
            UPDATE "Vendedores"
            SET "Situacao" = 'Inativo',
                "DtExclusao" = CASE
                    WHEN "DtExclusao" IS NULL THEN {utcNow}
                    ELSE "DtExclusao"
                END,
                "DtAlteracao" = {utcNow}
            WHERE LOWER(TRIM("Situacao")) = 'inativo'
              AND ("Situacao" != 'Inativo' OR "DtExclusao" IS NULL);
            """);
    }

    private static HashSet<string> ReadBusinessTableNames(DbConnection connection)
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
                    "The existing SQLite database has tables but does not match the expected business schema. No migration was applied.");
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
                    $"The existing SQLite table '{tableName}' is missing expected columns. No migration was applied.");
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
