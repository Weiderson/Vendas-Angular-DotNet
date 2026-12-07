using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using WebApi.Controllers.v1;
using WebApi.Contracts;
using WebApi.Domain.Model;
using WebApi.Infrastructure;

namespace Vendas.IntegrationTests.Unitarios;

public sealed class VendedorTests : IDisposable
{
    private readonly SqliteConnection connection;
    private readonly SqliteContext db;

    public VendedorTests()
    {
        connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        db = new SqliteContext(new DbContextOptionsBuilder<SqliteContext>().UseSqlite(connection).Options);
        db.Database.EnsureCreated();
    }

    [Fact]
    public async Task ExclusaoLogicaInativaEPermiteReativar()
    {
        var vendedor = new Vendedor
        {
            NomeCompleto = "Pessoa", DocumentoTipo = "Outro", DocumentoNumero = "123",
            Telefone = "123", Relacionamento = "Contratado", Situacao = "Ativo", Email = "pessoa@example.invalid"
        };
        db.Vendedores.Add(vendedor);
        await db.SaveChangesAsync();
        var controller = new VendedorController(db, NullLogger<VendedorController>.Instance);

        Assert.IsType<OkResult>(await controller.Delete(vendedor.Id!.Value));
        Assert.Equal("Inativo", vendedor.Situacao);
        Assert.NotNull(vendedor.DtExclusao);
        Assert.NotNull(vendedor.DtAlteracao);
        var ativos = Assert.IsType<OkObjectResult>(await controller.Get());
        Assert.Empty(Assert.IsType<List<Vendedor>>(ativos.Value));

        Assert.IsType<NoContentResult>(await controller.UpdateStatus(
            vendedor.Id.Value, new VendedorStatusRequest { Ativo = true }, CancellationToken.None));
        Assert.Equal("Ativo", vendedor.Situacao);
        Assert.Null(vendedor.DtExclusao);
    }

    [Fact]
    public async Task PutValidaSituacaoERelacionamentoESincronizaExclusao()
    {
        var vendedor = new Vendedor
        {
            NomeCompleto = "Pessoa", DocumentoTipo = "Outro", DocumentoNumero = "123",
            Telefone = "123", Relacionamento = "Contratado", Situacao = "Ativo", Email = "pessoa@example.invalid"
        };
        db.Vendedores.Add(vendedor);
        await db.SaveChangesAsync();
        var entrada = new Vendedor
        {
            Id = vendedor.Id, NomeCompleto = vendedor.NomeCompleto, DocumentoTipo = vendedor.DocumentoTipo,
            DocumentoNumero = vendedor.DocumentoNumero, Telefone = vendedor.Telefone,
            Relacionamento = "Cliente", Situacao = "Inativo", Email = vendedor.Email
        };
        var controller = new VendedorController(db, NullLogger<VendedorController>.Instance);
        Assert.IsType<BadRequestObjectResult>(await controller.Update(entrada));
        entrada.Relacionamento = "Externo";
        entrada.Situacao = "desconhecido";
        Assert.IsType<BadRequestObjectResult>(await controller.Update(entrada));
        entrada.Situacao = "Inativo";
        Assert.IsType<OkResult>(await controller.Update(entrada));
        Assert.NotNull(vendedor.DtExclusao);
        var exclusao = vendedor.DtExclusao;
        Assert.IsType<OkResult>(await controller.Update(entrada));
        Assert.Equal(exclusao, vendedor.DtExclusao);
        entrada.Situacao = "Ativo";
        Assert.IsType<OkResult>(await controller.Update(entrada));
        Assert.Null(vendedor.DtExclusao);
    }

    [Fact]
    public async Task PatchReparaSituacaoInativaSemData()
    {
        var vendedor = new Vendedor
        {
            NomeCompleto = "Pessoa", DocumentoTipo = "Outro", DocumentoNumero = "123",
            Telefone = "123", Relacionamento = "Contratado", Situacao = "Inativo", Email = "pessoa@example.invalid"
        };
        db.Vendedores.Add(vendedor);
        await db.SaveChangesAsync();
        var controller = new VendedorController(db, NullLogger<VendedorController>.Instance);
        Assert.IsType<NoContentResult>(await controller.UpdateStatus(
            vendedor.Id!.Value, new VendedorStatusRequest { Ativo = false }, CancellationToken.None));
        Assert.NotNull(vendedor.DtExclusao);
    }

    [Fact]
    public async Task DetalhesUsamDataDeBrasiliaInclusiveParaRegistrosAntigos()
    {
        var vendedor = new Vendedor
        {
            NomeCompleto = "Pessoa", DocumentoTipo = "Outro", DocumentoNumero = "123",
            Telefone = "123", Relacionamento = "Contratado", Situacao = "Inativo",
            Email = "pessoa@example.invalid",
            DtInclusao = new DateTime(2026, 1, 1, 1, 0, 0, DateTimeKind.Unspecified),
            DtExclusao = new DateTime(2026, 1, 2, 1, 0, 0, DateTimeKind.Unspecified)
        };
        db.Vendedores.Add(vendedor);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var controller = new VendedorController(db, NullLogger<VendedorController>.Instance);
        var result = Assert.IsType<OkObjectResult>(await controller.Get(vendedor.Id!.Value, CancellationToken.None));
        var detalhes = Assert.IsType<VendedorDetalhesResponse>(result.Value);
        Assert.Equal(new DateOnly(2025, 12, 31), detalhes.DtInclusao);
        Assert.Equal(new DateOnly(2026, 1, 1), detalhes.DtExclusao);
    }

    public void Dispose()
    {
        db.Dispose();
        connection.Dispose();
    }
}
