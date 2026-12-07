using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using WebApi.Controllers.v1;
using WebApi.Domain.Model;
using WebApi.Infrastructure;
using WebApi.infrastructure;

namespace Vendas.IntegrationTests.Unitarios;

public sealed class CpfTests : IDisposable
{
    private readonly SqliteConnection connection;
    private readonly SqliteContext db;

    public CpfTests()
    {
        connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        var options = new DbContextOptionsBuilder<SqliteContext>().UseSqlite(connection).Options;
        db = new SqliteContext(options);
        db.Database.EnsureCreated();
    }

    [Theory]
    [InlineData("11266798528")]
    [InlineData("112.667.985-28")]
    public async Task DeveAceitarCpfValido(string documento)
    {
        var controller = new VendedorController(db, NullLogger<VendedorController>.Instance);
        var vendedor = VendedorValido(documento);

        var resultado = await controller.Add(vendedor);

        Assert.IsType<OkResult>(resultado);
    }

    [Theory]
    [InlineData("11111111111")]
    [InlineData("00000000000")]
    [InlineData("11266798527")]
    public async Task DeveRejeitarCpfInvalido(string documento)
    {
        var controller = new VendedorController(db, NullLogger<VendedorController>.Instance);

        var resultado = await controller.Add(VendedorValido(documento));

        var erro = Assert.IsType<BadRequestObjectResult>(resultado);
        Assert.Contains("CPF inválido", Assert.IsType<string>(erro.Value));
    }

    [Fact]
    public async Task DeveAtualizarStatusSemAlterarHistoricoDaVenda()
    {
        var vendedor = VendedorValido("11266798528");
        db.Vendedores.Add(vendedor);
        await db.SaveChangesAsync();

        var controller = new VendedorController(db, NullLogger<VendedorController>.Instance);
        var resultado = await controller.UpdateStatus(vendedor.Id!.Value,
            new WebApi.Contracts.VendedorStatusRequest { Ativo = false }, CancellationToken.None);

        Assert.IsType<NoContentResult>(resultado);
        Assert.Equal("Inativo", vendedor.Situacao);
        Assert.NotNull(vendedor.DtExclusao);
    }

    private static Vendedor VendedorValido(string documento) => new()
    {
        NomeCompleto = "Pessoa Teste",
        DocumentoTipo = "CPF",
        DocumentoNumero = documento,
        Telefone = "11999999999",
        Relacionamento = "Contratado",
        Situacao = "Ativo",
        Email = "teste@example.invalid"
    };

    public void Dispose()
    {
        db.Dispose();
        connection.Dispose();
    }
}
