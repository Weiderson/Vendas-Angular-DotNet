using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WebApp.Data;
using WebApp.Models;

namespace Vendas.IntegrationTests.Unitarios;

public sealed class IdentitySqliteImporterTests
{
    [Fact]
    public async Task PreservaSenhaEPerfilERodeNovamenteSemDuplicarContas()
    {
        await using var sourceConnection = new SqliteConnection("Data Source=:memory:");
        await using var destinationConnection = new SqliteConnection("Data Source=:memory:");
        await sourceConnection.OpenAsync();
        await destinationConnection.OpenAsync();
        await using var source = CreateContext(sourceConnection);
        await using var destination = CreateContext(destinationConnection);
        await source.Database.EnsureCreatedAsync();
        await destination.Database.EnsureCreatedAsync();

        var user = TestUser();
        var passwordHasher = new PasswordHasher<Users>();
        user.PasswordHash = passwordHasher.HashPassword(user, "SenhaSintetica123!");
        source.Users.Add(user);
        source.Roles.Add(Role("original"));
        source.UserRoles.Add(new IdentityUserRole<string> { UserId = user.Id, RoleId = "original" });
        await source.SaveChangesAsync();

        destination.Roles.Add(Role("preexistente"));
        await destination.SaveChangesAsync();

        Assert.Equal((1, 0), await IdentitySqliteImporter.ImportAsync(source, destination));
        Assert.Equal((0, 1), await IdentitySqliteImporter.ImportAsync(source, destination));

        var imported = await destination.Users.SingleAsync();
        Assert.Equal(user.Id, imported.Id);
        Assert.True(imported.EmailConfirmed);
        Assert.Equal(user.SecurityStamp, imported.SecurityStamp);
        Assert.Equal(PasswordVerificationResult.Success,
            passwordHasher.VerifyHashedPassword(imported, imported.PasswordHash!, "SenhaSintetica123!"));
        Assert.Equal("preexistente", (await destination.UserRoles.SingleAsync()).RoleId);
        Assert.Single(await destination.Roles.ToListAsync());
    }

    [Fact]
    public async Task ConflitoDeEmailNoDestinoMantemDadosExistentes()
    {
        await using var sourceConnection = new SqliteConnection("Data Source=:memory:");
        await using var destinationConnection = new SqliteConnection("Data Source=:memory:");
        await sourceConnection.OpenAsync();
        await destinationConnection.OpenAsync();
        await using var source = CreateContext(sourceConnection);
        await using var destination = CreateContext(destinationConnection);
        await source.Database.EnsureCreatedAsync();
        await destination.Database.EnsureCreatedAsync();

        source.Users.Add(TestUser());
        source.Roles.Add(Role("original"));
        await source.SaveChangesAsync();

        var existing = TestUser();
        existing.Id = "outro-identificador";
        destination.Users.Add(existing);
        await destination.SaveChangesAsync();

        await Assert.ThrowsAsync<InvalidDataException>(() => IdentitySqliteImporter.ImportAsync(source, destination));

        destination.ChangeTracker.Clear();
        Assert.Equal(existing.Id, (await destination.Users.SingleAsync()).Id);
        Assert.Empty(await destination.Roles.ToListAsync());
    }

    private static SqliteUserContext CreateContext(SqliteConnection connection) =>
        new(new DbContextOptionsBuilder<SqliteUserContext>().UseSqlite(connection).Options);

    private static IdentityRole Role(string id) =>
        new() { Id = id, Name = "Administrador", NormalizedName = "ADMINISTRADOR" };

    private static Users TestUser() => new()
    {
        Id = "conta-origem",
        UserName = "conta@teste.invalid",
        NormalizedUserName = "CONTA@TESTE.INVALID",
        Email = "conta@teste.invalid",
        NormalizedEmail = "CONTA@TESTE.INVALID",
        EmailConfirmed = true,
        PasswordHash = "hash-sintetico",
        SecurityStamp = "selo-sintetico"
    };
}
