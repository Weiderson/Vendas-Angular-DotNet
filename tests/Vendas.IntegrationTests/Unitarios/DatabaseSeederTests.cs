using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using WebApi.Infrastructure;
using WebApp.Services;

namespace Vendas.IntegrationTests.Unitarios;

public sealed class DatabaseSeederTests
{
    [Theory]
    [InlineData(2025, 4_000_000L, 666_666L, 4_005_000, 4)]
    [InlineData(2026, 4_300_000L, 716_666L, 4_190_000, 1)]
    public async Task SeedDeveGerarVendasVariadasComMetasEsperadas(
        int ano, long metaGeral, long metaIndividual, int totalEsperado, int vendedoresNaMeta)
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var apiOptions = new DbContextOptionsBuilder<WebApi.infrastructure.Context>()
            .UseSqlite(connection).Options;
        using var api = new WebApi.infrastructure.Context(apiOptions);
        await api.Database.EnsureCreatedAsync();
        DatabaseSeeder.Seed(api);

        var appOptions = new DbContextOptionsBuilder<WebApp.Data.AppContext>()
            .UseSqlite(connection).Options;
        using var app = new WebApp.Data.AppContext(appOptions);
        var resultado = await new PainelVendedoresService(app).ObterAsync(false, ano);
        var vendas = api.Vendas.AsEnumerable().Where(v => v.DtInclusao.Year == ano).ToList();

        Assert.Equal(6, resultado.QuantidadeVendedoresAtivos);
        Assert.Equal(1, api.Vendedores.Count(v => v.Relacionamento == "Externo"));
        Assert.Equal(5, api.Vendedores.Count(v => v.Relacionamento == "Contratado"));
        Assert.Equal(6, resultado.Vendedores.Count);
        Assert.Equal(metaGeral, resultado.Projecao);
        Assert.Equal(metaIndividual, resultado.ProjecaoIndividual);
        Assert.Equal((decimal)totalEsperado, resultado.TotalVendasAtivas);
        Assert.Equal(vendedoresNaMeta, resultado.Vendedores.Count(v => v.ValorTotal >= v.MetaIndividual));
        Assert.All(resultado.Vendedores, v => Assert.InRange(v.ValorTotal, metaIndividual * 0.93m, metaIndividual * 1.06m));
        Assert.Equal(6, resultado.Vendedores.Select(v => v.ValorTotal).Distinct().Count());
        Assert.Equal(30, vendas.Count);
        Assert.All(vendas.GroupBy(v => v.VendedorId), grupo => Assert.Equal(5, grupo.Count()));
        Assert.All(vendas.GroupBy(v => v.DtInclusao.Month), grupo =>
            Assert.Equal(6, grupo.Select(v => v.Valor).Distinct().Count()));
        Assert.All(vendas, venda => Assert.InRange(venda.Valor, 1m, metaIndividual - 1m));
    }

    [Fact]
    public void MigracaoPreservaDadosEImpoeVinculosEFotoUnica()
    {
        using var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        connection.Open();
        using var db = new SqliteContext(new DbContextOptionsBuilder<SqliteContext>().UseSqlite(connection).Options);
        db.GetService<IMigrator>().Migrate("20261202193000_UniqueProjecaoAno");
        // Use as colunas da versão antiga para simular um banco já em uso.
        db.Database.ExecuteSqlRaw("""
            INSERT INTO "Vendedores" ("Id", "NomeCompleto", "DocumentoTipo", "DocumentoNumero", "Telefone",
                "Relacionamento", "Situacao", "Email", "DtInclusao")
            VALUES (1, 'Ana Costa', 'CPF', '12345678901', '11999999999',
                'Contratado', 'Ativo', 'ana@example.invalid', '2025-01-01');
            INSERT INTO "Vendas" ("VendedorId", "Descricao", "Valor", "DtInclusao")
            VALUES (1, 'Venda anterior à migração', '125.50', '2026-01-01');
            INSERT INTO "Fotos" ("VendedorId", "TipoArquivo", "ConteudoArquivo", "DtInclusao")
            VALUES (1, 'image/jpeg', X'01', '2026-01-01');
            INSERT INTO "Projecoes" ("Ano", "Valor") VALUES ('2026', 100000);
            """);
        db.Database.ExecuteSqlRaw(
            """INSERT INTO "Vendas" ("Id", "VendedorId", "Descricao", "Valor", "DtInclusao") VALUES (1000, 1, 'teste', '1', '2026-01-01');""");
        db.Database.ExecuteSqlRaw("""DELETE FROM "Vendas" WHERE "Id" = 1000;""");

        SqliteMigrationBootstrapper.Apply(db);

        Assert.Equal(125.50m, Assert.Single(db.Vendas).Valor);
        Assert.Equal(1, Assert.Single(db.Fotos).VendedorId);
        var meta = Assert.Single(db.Projecoes);
        Assert.Equal(100_000, meta.Valor);
        Assert.Null(meta.RateioJson);
        db.Database.ExecuteSqlRaw(
            """INSERT INTO "Vendas" ("VendedorId", "Descricao", "Valor", "DtInclusao") VALUES (1, 'teste', '1', '2026-01-01');""");
        Assert.True(db.Vendas.Max(v => v.Id) > 1000);
        Assert.Throws<SqliteException>(() => db.Database.ExecuteSqlRaw(
            """INSERT INTO "Fotos" ("VendedorId", "TipoArquivo", "ConteudoArquivo", "DtInclusao") VALUES (1, 'image/jpeg', X'01', '2026-01-01');"""));
        Assert.Throws<SqliteException>(() => db.Database.ExecuteSqlRaw(
            """INSERT INTO "Vendas" ("VendedorId", "Descricao", "Valor", "DtInclusao") VALUES (99999, 'teste', '1', '2026-01-01');"""));
        Assert.Throws<SqliteException>(() => db.Database.ExecuteSqlRaw("""DELETE FROM "Vendedores" WHERE "Id" = 1;"""));
    }

    [Fact]
    public void MigracaoInterrompeSemApagarQuandoExistemOrfaos()
    {
        using var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        connection.Open();
        using var db = new SqliteContext(new DbContextOptionsBuilder<SqliteContext>().UseSqlite(connection).Options);
        db.GetService<IMigrator>().Migrate("20261202193000_UniqueProjecaoAno");
        db.Database.ExecuteSqlRaw(
            """INSERT INTO "Vendas" ("VendedorId", "Descricao", "Valor", "DtInclusao") VALUES (99999, 'teste', '1', '2026-01-01');""");

        Assert.Throws<InvalidOperationException>(() => SqliteMigrationBootstrapper.Apply(db));
        Assert.Equal(1, db.Vendas.Count());
        Assert.DoesNotContain("20261204120000_VinculosVendedor", db.Database.GetAppliedMigrations());
    }

    [Fact]
    public void SeedNaoRecriaFotoExcluidaDeBancoExistente()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = new SqliteContext(new DbContextOptionsBuilder<SqliteContext>().UseSqlite(connection).Options);
        db.Database.EnsureCreated();
        DatabaseSeeder.Seed(db);
        db.Fotos.Remove(db.Fotos.First());
        db.SaveChanges();

        DatabaseSeeder.Seed(db);

        Assert.Equal(5, db.Fotos.Count());
    }
}
