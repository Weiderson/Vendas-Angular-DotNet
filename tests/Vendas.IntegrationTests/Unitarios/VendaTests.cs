using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using WebApi.Controllers.v1;
using WebApi.Domain.Model;
using WebApi.Infrastructure;
using WebApp.Services;
using WebApp.ViewModels;

namespace Vendas.IntegrationTests.Unitarios;

public sealed class VendaTests : IDisposable
{
    private readonly SqliteConnection connection;
    private readonly SqliteContext db;

    public VendaTests()
    {
        connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        var options = new DbContextOptionsBuilder<SqliteContext>().UseSqlite(connection).Options;
        db = new SqliteContext(options);
        db.Database.EnsureCreated();
    }

    [Fact]
    public async Task DeveRejeitarVendaComDataFutura()
    {
        var controller = new VendaController(db, NullLogger<VendaController>.Instance);
        var venda = VendaValida();
        venda.DtInclusao = DateTime.Today.AddDays(1);

        var resultado = await controller.Add(venda);

        var erro = Assert.IsType<BadRequestObjectResult>(resultado);
        Assert.Contains("futura", Assert.IsType<string>(erro.Value));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    public async Task DeveRejeitarValorNaoPositivo(decimal valor)
    {
        db.Vendedores.Add(VendedorAtivo());
        await db.SaveChangesAsync();
        var vendedorId = db.Vendedores.Single().Id!.Value;
        var controller = new VendaController(db, NullLogger<VendaController>.Instance);

        var resultado = await controller.Add(new Venda
        {
            VendedorId = vendedorId,
            Descricao = "Venda",
            Valor = valor,
            DtInclusao = DateTime.Today
        });

        Assert.IsType<BadRequestObjectResult>(resultado);
    }

    [Fact]
    public async Task DeveRejeitarVendaDeVendedorInativo()
    {
        var vendedor = VendedorAtivo();
        vendedor.Situacao = "Inativo";
        db.Vendedores.Add(vendedor);
        await db.SaveChangesAsync();
        var controller = new VendaController(db, NullLogger<VendaController>.Instance);

        var resultado = await controller.Add(VendaValida(vendedor.Id!.Value));

        Assert.IsType<BadRequestObjectResult>(resultado);
    }

    [Fact]
    public async Task DeveBloquearEdicaoDeVendaQuandoVendedorEstaInativo()
    {
        var vendedor = VendedorAtivo();
        vendedor.Situacao = "Inativo";
        db.Vendedores.Add(vendedor);
        await db.SaveChangesAsync();
        db.Vendas.Add(VendaValida(vendedor.Id!.Value));
        await db.SaveChangesAsync();
        var venda = db.Vendas.Single();
        var controller = new VendaController(db, NullLogger<VendaController>.Instance);

        var resultado = await controller.Update(new Venda
        {
            Id = venda.Id,
            VendedorId = vendedor.Id!.Value,
            Descricao = "Alterada",
            Valor = 200,
            DtInclusao = DateTime.Today
        });

        Assert.IsType<BadRequestObjectResult>(resultado);
    }

    [Fact]
    public async Task CadastroConfirmadoInformaQuandoAtualizacaoDaListaFalha()
    {
        var service = new VendaServiceComFalhaNaConsulta();
        var controller = new WebApp.Controllers.VendaApiController(
            new WebApiClientSettings(new Uri("http://localhost")),
            NullLogger<WebApp.Controllers.VendaApiController>.Instance, service)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };

        var result = Assert.IsType<JsonResult>(await controller.CreateSale(new WebApp.Model.Venda()));
        var json = System.Text.Json.JsonSerializer.SerializeToElement(result.Value);
        Assert.True(service.Criada);
        Assert.True(json.GetProperty("operacaoConcluida").GetBoolean());
        Assert.Contains("lista", json.GetProperty("message").GetString());
    }

    private sealed class VendaServiceComFalhaNaConsulta : IVendaApiService
    {
        public bool Criada { get; private set; }
        public Task<IReadOnlyList<VendaVM>> ObterVendasAsync(CancellationToken cancellationToken = default)
            => throw new HttpRequestException("Falha sintética");
        public Task<IReadOnlyList<VendedorVendaOptionVM>> ObterVendedoresAtivosAsync(CancellationToken cancellationToken = default)
            => throw new NotImplementedException();
        public Task CriarVendaAsync(WebApp.Model.Venda venda, CancellationToken cancellationToken = default)
        {
            Criada = true;
            return Task.CompletedTask;
        }
        public Task AtualizarVendaAsync(WebApp.Model.Venda venda, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();
        public Task ExcluirVendaAsync(long id, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();
    }

    private static Venda VendaValida(long vendedorId = 1) => new()
    {
        VendedorId = vendedorId,
        Descricao = "Venda teste",
        Valor = 100,
        DtInclusao = DateTime.Today
    };

    private static Vendedor VendedorAtivo() => new()
    {
        NomeCompleto = "Pessoa",
        DocumentoTipo = "Outro",
        DocumentoNumero = "123",
        Telefone = "123",
        Relacionamento = "Cliente",
        Situacao = "Ativo",
        Email = "pessoa@example.invalid"
    };

    public void Dispose()
    {
        db.Dispose();
        connection.Dispose();
    }
}
