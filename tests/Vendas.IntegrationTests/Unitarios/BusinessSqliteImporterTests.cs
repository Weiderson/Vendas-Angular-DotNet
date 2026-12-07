using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WebApi.Domain.Model;
using WebApi.Infrastructure;

namespace Vendas.IntegrationTests.Unitarios;

public sealed class BusinessSqliteImporterTests
{
    [Fact]
    public async Task LeOsDadosComIdentificadoresVinculosFotosEDatas()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var source = new SqliteContext(
            new DbContextOptionsBuilder<SqliteContext>().UseSqlite(connection).Options);
        await source.Database.EnsureCreatedAsync();

        var instante = new DateTime(2026, 1, 1, 2, 30, 0);
        var diaDaVenda = new DateTime(2025, 12, 31);
        source.Vendedores.Add(new Vendedor
        {
            Id = 7, NomeCompleto = "Vendedor de teste", DocumentoTipo = "CPF", DocumentoNumero = "123",
            Telefone = "123", Relacionamento = "Externo", Situacao = "Inativo", Email = "teste@example.invalid",
            DtInclusao = instante, DtExclusao = instante
        });
        source.Vendas.Add(new Venda
        {
            Id = 30, VendedorId = 7, Descricao = "Venda de teste", Valor = 19.99m,
            DtInclusao = diaDaVenda, DtAlteracao = instante
        });
        source.Projecoes.Add(new Projecao { Id = 4, Ano = "2025", Valor = 100, DtInclusao = instante });
        source.Fotos.Add(new Foto
        {
            Id = 55, VendedorId = 7, NomeArquivo = "foto.jpg", TipoArquivo = "image/jpeg",
            ConteudoArquivo = [1, 2, 3], DtInclusao = instante
        });
        await source.SaveChangesAsync();

        var snapshot = await BusinessSqliteImporter.ReadSourceAsync(source);

        var vendedor = Assert.Single(snapshot.Vendedores);
        var venda = Assert.Single(snapshot.Vendas);
        var foto = Assert.Single(snapshot.Fotos);
        Assert.Equal(7L, vendedor.Id);
        Assert.Equal(30L, venda.Id);
        Assert.Equal(vendedor.Id, venda.VendedorId);
        Assert.Equal(19.99m, venda.Valor);
        Assert.Equal(diaDaVenda, venda.DtInclusao);
        Assert.Equal(DateTimeKind.Unspecified, venda.DtInclusao.Kind);
        Assert.Equal(DateTimeKind.Utc, venda.DtAlteracao!.Value.Kind);
        Assert.Equal(instante, vendedor.DtExclusao);
        Assert.Equal(DateTimeKind.Utc, vendedor.DtExclusao!.Value.Kind);
        Assert.Equal(4L, Assert.Single(snapshot.Projecoes).Id);
        Assert.Equal(vendedor.Id, foto.VendedorId);
        Assert.Equal(new byte[] { 1, 2, 3 }, foto.ConteudoArquivo);
    }

    [Fact]
    public async Task RecusaUmaOrigemVazia()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var source = new SqliteContext(
            new DbContextOptionsBuilder<SqliteContext>().UseSqlite(connection).Options);
        await source.Database.EnsureCreatedAsync();

        await Assert.ThrowsAsync<InvalidDataException>(() => BusinessSqliteImporter.ReadSourceAsync(source));
    }
}
