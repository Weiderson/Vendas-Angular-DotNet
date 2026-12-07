using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using WebApi.Infrastructure;
using BusinessContext = WebApp.Data.AppContext;

namespace Vendas.IntegrationTests.Unitarios;

public sealed class PostgresBusinessTests
{
    private const string ConnectionString = "Host=localhost;Database=vendas_db;Username=vendas";

    [Fact]
    public void ApiEPainelUsamMesmoTipoParaDataComercialDaVenda()
    {
        using var api = new PostgresContext(new DbContextOptionsBuilder<PostgresContext>()
            .UseNpgsql(ConnectionString).Options);
        using var painel = new BusinessContext(new DbContextOptionsBuilder<BusinessContext>()
            .UseNpgsql(ConnectionString).Options);
        var diaComercial = new DateTime(2026, 1, 1);

        var colunaApi = api.Model.FindEntityType(typeof(WebApi.Domain.Model.Venda))!
            .FindProperty(nameof(WebApi.Domain.Model.Venda.DtInclusao))!;
        var colunaPainel = painel.Model.FindEntityType(typeof(WebApp.Model.Venda))!
            .FindProperty(nameof(WebApp.Model.Venda.DtInclusao))!;

        Assert.Equal("timestamp without time zone", colunaApi.GetColumnType());
        Assert.Equal(colunaApi.GetColumnType(), colunaPainel.GetColumnType());
        var consulta = painel.Vendas.Where(v => v.DtInclusao >= diaComercial).ToQueryString();
        Assert.Contains("\"DtInclusao\" >=", consulta);
    }

    [Fact]
    public void MigracaoPostgresCriaVinculosEIndicesDoBancoDeNegocio()
    {
        using var api = new PostgresContext(new DbContextOptionsBuilder<PostgresContext>()
            .UseNpgsql(ConnectionString).Options);

        var sql = api.GetService<IMigrator>().GenerateScript(options: MigrationsSqlGenerationOptions.Idempotent);

        Assert.Contains("CREATE TABLE \"Vendas\"", sql);
        Assert.Contains("CREATE TABLE \"Fotos\"", sql);
        Assert.Contains("CREATE UNIQUE INDEX \"IX_Fotos_VendedorId\"", sql);
        Assert.Contains("CREATE UNIQUE INDEX \"IX_Projecoes_Ano\"", sql);
        Assert.Contains("REFERENCES \"Vendedores\" (\"Id\") ON DELETE RESTRICT", sql);
    }
}
