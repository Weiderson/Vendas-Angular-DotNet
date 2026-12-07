using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WebApp.Data;
using WebApp.Model;
using WebApp.Services;
using WebApp.Models;

namespace Vendas.IntegrationTests.Unitarios;

public sealed class PainelVendedoresTests : IDisposable
{
    private readonly SqliteConnection connection;
    private readonly WebApp.Data.AppContext db;

    public PainelVendedoresTests()
    {
        connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        var options = new DbContextOptionsBuilder<WebApp.Data.AppContext>().UseSqlite(connection).Options;
        db = new WebApp.Data.AppContext(options);
        db.Database.EnsureCreated();
    }

    [Fact]
    public async Task DeveCalcularTotalEMetaIndividualDosVendedoresAtivos()
    {
        var ano = DateTime.UtcNow.Year;
        db.Projecoes.Add(new WebApp.Domain.Model.Projecao { Ano = ano.ToString(), Valor = 300000 });
        db.Vendedores.AddRange(
            Vendedor("Ativo", "Ana"),
            Vendedor("Ativo", "Beto"),
            Vendedor("Inativo", "Caio"));
        await db.SaveChangesAsync();
        db.Vendas.AddRange(
            Venda(db.Vendedores.Single(v => v.NomeCompleto == "Ana").Id, 100000, ano),
            Venda(db.Vendedores.Single(v => v.NomeCompleto == "Beto").Id, 50000, ano),
            Venda(db.Vendedores.Single(v => v.NomeCompleto == "Caio").Id, 25000, ano));
        await db.SaveChangesAsync();
        var service = new PainelVendedoresService(db);

        var resultado = await service.ObterAsync(incluirInativos: false, ano);

        Assert.Equal(150000m, resultado.TotalVendasAtivas);
        Assert.Equal(137500L, resultado.ProjecaoIndividual);
        Assert.Equal(25000m, resultado.VendasInativosAno);
        Assert.Equal(2, resultado.QuantidadeVendedoresAtivos);
        Assert.Equal(2, resultado.Vendedores.Count);
    }

    [Fact]
    public async Task DeveIncluirInativosQuandoSolicitado()
    {
        var ano = DateTime.UtcNow.Year;
        db.Vendedores.AddRange(Vendedor("Ativo", "Ana"), Vendedor("Inativo", "Caio"));
        await db.SaveChangesAsync();
        var service = new PainelVendedoresService(db);

        var resultado = await service.ObterAsync(incluirInativos: true, ano);

        Assert.Equal(2, resultado.Vendedores.Count);
        Assert.Contains(resultado.Vendedores, vendedor => vendedor.Situacao == "Inativo");
    }

    [Fact]
    public async Task DeveManterVendedorInativoComVendaNoHistorico()
    {
        var ano = DateTime.UtcNow.Year;
        var vendedor = Vendedor("Inativo", "Caio");
        db.Vendedores.Add(vendedor);
        await db.SaveChangesAsync();
        db.Vendas.Add(Venda(vendedor.Id, 40000, ano));
        await db.SaveChangesAsync();
        var service = new PainelVendedoresService(db);

        var resultado = await service.ObterAsync(incluirInativos: true, ano);
        var item = Assert.Single(resultado.Vendedores);

        Assert.Equal("Inativo", item.Situacao);
        Assert.Equal(40000m, item.ValorTotal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(999)]
    [InlineData(9999)]
    public async Task DeveRejeitarAnoForaDoIntervalo(int ano)
    {
        var service = new PainelVendedoresService(db);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.ObterAsync(false, ano));
    }

    [Fact]
    public async Task DevePreservarMetaLongaEPrimeiraVendaNaoExcluida()
    {
        const int ano = 2026;
        var vendedor = Vendedor("Ativo", "Ana");
        db.Vendedores.Add(vendedor);
        db.Projecoes.Add(new WebApp.Domain.Model.Projecao { Ano = "2026", Valor = 3_000_000_000 });
        await db.SaveChangesAsync();
        var excluida = Venda(vendedor.Id, 100, ano);
        excluida.DtInclusao = new DateTime(ano, 1, 1);
        excluida.DtExclusao = DateTime.UtcNow;
        var primeira = Venda(vendedor.Id, 100, ano);
        primeira.DtInclusao = new DateTime(ano, 2, 1);
        var posterior = Venda(vendedor.Id, 100, ano);
        posterior.DtInclusao = new DateTime(ano, 3, 1);
        db.Vendas.AddRange(posterior, excluida, primeira);
        await db.SaveChangesAsync();

        var resultado = await new PainelVendedoresService(db).ObterAsync(false, ano);
        Assert.Equal(3_000_000_000L, resultado.Projecao);
        Assert.Equal(primeira.DtInclusao, Assert.Single(resultado.Vendedores).DataPrimeiraVenda);
    }

    private static WebApp.Models.Vendedor Vendedor(string situacao, string nome) => new()
    {
        NomeCompleto = nome,
        DocumentoTipo = "Outro",
        DocumentoNumero = Guid.NewGuid().ToString("N"),
        Telefone = "123",
        Relacionamento = "Cliente",
        Situacao = situacao,
        Email = nome.ToLowerInvariant() + "@example.invalid",
        DtInclusao = DateTime.UtcNow.AddYears(-1)
    };

    private static Venda Venda(long? vendedorId, decimal valor, int ano) => new()
    {
        VendedorId = vendedorId!.Value,
        Descricao = "Venda teste",
        Valor = valor,
        DtInclusao = new DateTime(ano, 6, 1)
    };

    public void Dispose()
    {
        db.Dispose();
        connection.Dispose();
    }
}
