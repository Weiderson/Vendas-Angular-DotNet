using System.Data;
using System.Data.Common;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using WebApp.Models;

namespace WebApp.Data;

public static class IdentitySqliteImporter
{
    public static async Task<int> ExecuteAsync(string[] args)
    {
        if (args.Length != 2)
        {
            Console.Error.WriteLine("Uso: --importar-acessos <caminho-do-WebAppUsers.db>");
            return 1;
        }

        var sourcePath = Path.GetFullPath(args[1]);
        if (!File.Exists(sourcePath))
        {
            Console.Error.WriteLine("O arquivo SQLite de origem não foi encontrado.");
            return 1;
        }

        var destinationConnection = Environment.GetEnvironmentVariable("ConnectionStrings__PostgresUsersDatabase");
        if (string.IsNullOrWhiteSpace(destinationConnection))
        {
            Console.Error.WriteLine("Configure ConnectionStrings__PostgresUsersDatabase para o banco de contas.");
            return 1;
        }

        var sourceConnection = new SqliteConnectionStringBuilder
        {
            DataSource = sourcePath,
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false
        };
        await using var source = new SqliteUserContext(new DbContextOptionsBuilder<SqliteUserContext>()
            .UseSqlite(sourceConnection.ToString()).Options);
        await using var destination = new PostgresUserContext(new DbContextOptionsBuilder<PostgresUserContext>()
            .UseNpgsql(destinationConnection).Options);

        try
        {
            await destination.Database.MigrateAsync();
            var result = await ImportAsync(source, destination);
            Console.WriteLine($"Importação concluída. Contas novas: {result.Imported}. Já presentes: {result.Existing}.");
            return 0;
        }
        catch (InvalidDataException exception)
        {
            Console.Error.WriteLine(exception.Message);
        }
        catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.UndefinedTable)
        {
            Console.Error.WriteLine($"O esquema do banco de contas está incompleto (SQLSTATE {exception.SqlState}).");
            Console.Error.WriteLine(exception.MessageText);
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

    public static async Task<(int Imported, int Existing)> ImportAsync(SqliteUserContext source, UserContext destination)
    {
        await source.Database.OpenConnectionAsync();
        await using var sourceSnapshot = ((SqliteConnection)source.Database.GetDbConnection()).BeginTransaction(deferred: true);
        await using var sourceRead = await source.Database.UseTransactionAsync(sourceSnapshot);

        if (await source.UserClaims.AnyAsync() || await source.RoleClaims.AnyAsync()
            || await source.UserLogins.AnyAsync() || await source.UserTokens.AnyAsync())
        {
            throw new InvalidDataException("A origem tem permissões individuais, logins externos ou tokens que exigem uma migração própria.");
        }

        var sourceUsers = await source.Users.AsNoTracking().ToListAsync();
        if (sourceUsers.Any(user => string.IsNullOrWhiteSpace(user.NormalizedUserName)
                || string.IsNullOrWhiteSpace(user.NormalizedEmail) || string.IsNullOrWhiteSpace(user.PasswordHash))
            || sourceUsers.Select(user => user.NormalizedEmail).Distinct(StringComparer.Ordinal).Count() != sourceUsers.Count
            || sourceUsers.Select(user => user.NormalizedUserName).Distinct(StringComparer.Ordinal).Count() != sourceUsers.Count)
        {
            throw new InvalidDataException("A origem tem contas duplicadas ou sem os dados necessários para entrar.");
        }

        var sourceRoles = await source.Roles.AsNoTracking().ToListAsync();
        var sourceMemberships = (await source.UserRoles.AsNoTracking().ToListAsync()).ToLookup(link => link.UserId);

        var sourceUserIds = sourceUsers.Select(user => user.Id).ToHashSet(StringComparer.Ordinal);
        var sourceRoleIds = sourceRoles.Select(role => role.Id).ToHashSet(StringComparer.Ordinal);
        if (sourceMemberships.Any(group => !sourceUserIds.Contains(group.Key)
                || group.Any(link => !sourceRoleIds.Contains(link.RoleId))))
        {
            throw new InvalidDataException("A origem contém vínculos com contas ou perfis inexistentes.");
        }

        await sourceSnapshot.CommitAsync();

        await using var import = await destination.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var destinationRoles = await destination.Roles.ToListAsync();
        var roleIds = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var sourceRole in sourceRoles)
        {
            if (string.IsNullOrWhiteSpace(sourceRole.NormalizedName))
                throw new InvalidDataException("A origem contém um perfil sem nome normalizado.");

            var existingRole = destinationRoles.SingleOrDefault(role => role.NormalizedName == sourceRole.NormalizedName);
            if (existingRole is null)
            {
                if (destinationRoles.Any(role => role.Id == sourceRole.Id))
                    throw new InvalidDataException("O destino contém um perfil com o mesmo identificador e nome diferente.");

                destination.Roles.Add(sourceRole);
                destinationRoles.Add(sourceRole);
            }

            roleIds.Add(sourceRole.Id, existingRole?.Id ?? sourceRole.Id);
        }

        var existingUsers = await destination.Users.ToListAsync();
        var destinationMemberships = (await destination.UserRoles.AsNoTracking().ToListAsync()).ToLookup(link => link.UserId);
        var imported = 0;
        foreach (var user in sourceUsers)
        {
            var expectedRoles = sourceMemberships[user.Id].Select(link => roleIds[link.RoleId]).ToHashSet(StringComparer.Ordinal);
            var existingUser = existingUsers.SingleOrDefault(existing => existing.Id == user.Id);
            if (existingUser is not null)
            {
                if (existingUser.NormalizedUserName != user.NormalizedUserName
                    || existingUser.NormalizedEmail != user.NormalizedEmail
                    || existingUser.PasswordHash != user.PasswordHash
                    || existingUser.SecurityStamp != user.SecurityStamp
                    || !expectedRoles.SetEquals(destinationMemberships[user.Id].Select(link => link.RoleId)))
                {
                    throw new InvalidDataException("Uma conta já existe no destino com dados de acesso ou perfis diferentes. Nenhuma conta foi importada.");
                }

                continue;
            }

            if (existingUsers.Any(existing => existing.NormalizedUserName == user.NormalizedUserName
                    || existing.NormalizedEmail == user.NormalizedEmail))
            {
                throw new InvalidDataException("O destino já contém um dos logins ou e-mails com outro identificador. Nenhuma conta foi importada.");
            }

            user.LockoutEnd = user.LockoutEnd?.ToUniversalTime();
            destination.Users.Add(user);
            destination.UserRoles.AddRange(expectedRoles.Select(roleId =>
                new IdentityUserRole<string> { UserId = user.Id, RoleId = roleId }));
            imported++;
        }

        await destination.SaveChangesAsync();
        await import.CommitAsync();
        return (imported, sourceUsers.Count - imported);
    }
}
