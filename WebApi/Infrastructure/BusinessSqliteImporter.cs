using System.Data.Common;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using WebApi.Domain.Model;

namespace WebApi.Infrastructure;

public static class BusinessSqliteImporter
{
    public static async Task<int> ExecuteAsync(string[] args)
    {
        if (args.Length != 2)
        {
            Console.Error.WriteLine("Uso: --importar-dados <caminho-do-WebApi.db>");
            return 1;
        }

        var sourcePath = Path.GetFullPath(args[1]);
        if (!File.Exists(sourcePath))
        {
            Console.Error.WriteLine("O arquivo SQLite de origem não foi encontrado.");
            return 1;
        }

        var destinationConnection = Environment.GetEnvironmentVariable("ConnectionStrings__PostgresBusinessDatabase");
        if (string.IsNullOrWhiteSpace(destinationConnection))
        {
            Console.Error.WriteLine("Configure ConnectionStrings__PostgresBusinessDatabase para o banco de negócio.");
            return 1;
        }

        var sourceConnection = new SqliteConnectionStringBuilder
        {
            DataSource = sourcePath,
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false
        };
        await using var source = new SqliteContext(new DbContextOptionsBuilder<SqliteContext>()
            .UseSqlite(sourceConnection.ToString()).Options);
        await using var destination = new PostgresContext(new DbContextOptionsBuilder<PostgresContext>()
            .UseNpgsql(destinationConnection).Options);

        try
        {
            var data = await ReadSourceAsync(source);
            await destination.Database.MigrateAsync();
            await ImportAsync(destination, data);
            Console.WriteLine("Importação concluída.");
            Console.WriteLine($"Vendedores: {data.Vendedores.Count}. Vendas: {data.Vendas.Count}. "
                + $"Projeções: {data.Projecoes.Count}. Fotos: {data.Fotos.Count}.");
            return 0;
        }
        catch (InvalidDataException exception)
        {
            Console.Error.WriteLine(exception.Message);
        }
        catch (PostgresException exception)
        {
            Console.Error.WriteLine($"O PostgreSQL recusou a importação (SQLSTATE {exception.SqlState}).");
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException postgres)
        {
            Console.Error.WriteLine($"O PostgreSQL recusou a gravação (SQLSTATE {postgres.SqlState}).");
        }
        catch (InvalidOperationException exception) when (exception.InnerException is NpgsqlException)
        {
            Console.Error.WriteLine("O PostgreSQL não respondeu. Confira a porta e se o contêiner está ativo.");
        }
        catch (Exception exception) when (exception is DbException or DbUpdateException or TimeoutException)
        {
            Console.Error.WriteLine($"Não foi possível concluir a importação ({exception.GetType().Name}).");
        }

        return 1;
    }

    public static async Task<BusinessSnapshot> ReadSourceAsync(SqliteContext source)
    {
        await source.Database.OpenConnectionAsync();
        try
        {
            await using var snapshot = ((SqliteConnection)source.Database.GetDbConnection()).BeginTransaction(deferred: true);
            await using var transaction = await source.Database.UseTransactionAsync(snapshot);
            var data = new BusinessSnapshot(
                await source.Vendedores.AsNoTracking().ToListAsync(),
                await source.Vendas.AsNoTracking().ToListAsync(),
                await source.Projecoes.AsNoTracking().ToListAsync(),
                await source.Fotos.AsNoTracking().ToListAsync());

            if (data.Vendedores.Count == 0 && data.Vendas.Count == 0
                && data.Projecoes.Count == 0 && data.Fotos.Count == 0)
            {
                throw new InvalidDataException("O SQLite de origem está vazio.");
            }

            var vendedorIds = data.Vendedores.Select(vendedor => vendedor.Id).ToHashSet();
            if (data.Vendas.Any(venda => !vendedorIds.Contains(venda.VendedorId))
                || data.Fotos.Any(foto => !vendedorIds.Contains(foto.VendedorId)))
            {
                throw new InvalidDataException("A origem tem vendas ou fotos vinculadas a vendedores inexistentes.");
            }

            foreach (var vendedor in data.Vendedores)
            {
                vendedor.DtInclusao = AsUtc(vendedor.DtInclusao);
                vendedor.DtAlteracao = AsUtc(vendedor.DtAlteracao);
                vendedor.DtExclusao = AsUtc(vendedor.DtExclusao);
            }

            foreach (var venda in data.Vendas)
            {
                venda.DtAlteracao = AsUtc(venda.DtAlteracao);
                venda.DtExclusao = AsUtc(venda.DtExclusao);
            }

            foreach (var projecao in data.Projecoes)
            {
                projecao.DtInclusao = AsUtc(projecao.DtInclusao);
                projecao.DtAlteracao = AsUtc(projecao.DtAlteracao);
                projecao.DtExclusao = AsUtc(projecao.DtExclusao);
            }

            foreach (var foto in data.Fotos)
            {
                foto.DtInclusao = AsUtc(foto.DtInclusao);
                foto.DtExclusao = AsUtc(foto.DtExclusao);
            }

            await snapshot.CommitAsync();
            return data;
        }
        finally
        {
            await source.Database.CloseConnectionAsync();
        }
    }

    private static async Task ImportAsync(PostgresContext destination, BusinessSnapshot data)
    {
        await using var transaction = await destination.Database.BeginTransactionAsync();
        await destination.Database.ExecuteSqlRawAsync("""
            SET LOCAL lock_timeout = '5s';
            LOCK TABLE "Vendedores", "Vendas", "Projecoes", "Fotos" IN ACCESS EXCLUSIVE MODE;
            """);

        if (await destination.Vendedores.AnyAsync() || await destination.Vendas.AnyAsync()
            || await destination.Projecoes.AnyAsync() || await destination.Fotos.AnyAsync())
        {
            throw new InvalidDataException("O PostgreSQL já contém dados de negócio. A importação foi cancelada para preservar esses registros.");
        }

        destination.Vendedores.AddRange(data.Vendedores);
        destination.Vendas.AddRange(data.Vendas);
        destination.Projecoes.AddRange(data.Projecoes);
        destination.Fotos.AddRange(data.Fotos);
        await destination.SaveChangesAsync();

        // Os IDs vieram do SQLite. O próximo INSERT deve usar um número livre em cada tabela.
        await destination.Database.ExecuteSqlRawAsync("""
            DO $adjust_ids$
            DECLARE
                table_name text;
                identity_sequence regclass;
                next_sequence_id bigint;
                next_data_id bigint;
            BEGIN
                FOREACH table_name IN ARRAY ARRAY['Vendedores', 'Vendas', 'Projecoes', 'Fotos']
                LOOP
                    identity_sequence := pg_get_serial_sequence(format('%I', table_name), 'Id')::regclass;
                    EXECUTE format('SELECT last_value + CASE WHEN is_called THEN 1 ELSE 0 END FROM %s', identity_sequence)
                        INTO next_sequence_id;
                    EXECUTE format('SELECT COALESCE(MAX("Id"), 0) + 1 FROM %I', table_name) INTO next_data_id;
                    EXECUTE format('ALTER TABLE %I ALTER COLUMN "Id" RESTART WITH %s',
                        table_name, GREATEST(next_sequence_id, next_data_id, 1));
                END LOOP;
            END;
            $adjust_ids$;
            """);
        await transaction.CommitAsync();
    }

    private static DateTime AsUtc(DateTime value) => value.Kind == DateTimeKind.Local
        ? value.ToUniversalTime()
        : DateTime.SpecifyKind(value, DateTimeKind.Utc);

    private static DateTime? AsUtc(DateTime? value) => value.HasValue ? AsUtc(value.Value) : null;

    public sealed record BusinessSnapshot(
        IReadOnlyList<Vendedor> Vendedores,
        IReadOnlyList<Venda> Vendas,
        IReadOnlyList<Projecao> Projecoes,
        IReadOnlyList<Foto> Fotos);
}
