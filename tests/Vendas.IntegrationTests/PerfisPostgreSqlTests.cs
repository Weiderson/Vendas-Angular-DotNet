using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using WebApp.Data;
using WebApp.Models;
using WebApp.Services;
using Xunit;

namespace Vendas.IntegrationTests;

public sealed class PerfisPostgreSqlTests
{
    [RequerPostgreSql]
    public async Task AlteracoesSimultaneasPreservamUmAdministrador()
    {
        var esquema = $"perfis_{Guid.NewGuid():N}";
        var configuracao = new NpgsqlConnectionStringBuilder(
            Environment.GetEnvironmentVariable(RequerPostgreSqlAttribute.VariavelConexao)!);

        await using var conexao = new NpgsqlConnection(configuracao.ConnectionString);
        await conexao.OpenAsync();
        await using var criar = new NpgsqlCommand($"""CREATE SCHEMA "{esquema}" """, conexao);
        await criar.ExecuteNonQueryAsync();
        try
        {
            configuracao.SearchPath = esquema;
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddDbContext<PostgresUserContext>(options => options.UseNpgsql(configuracao.ConnectionString));
            services.AddScoped<UserContext>(provider => provider.GetRequiredService<PostgresUserContext>());
            services.AddIdentityCore<Users>().AddRoles<IdentityRole>().AddEntityFrameworkStores<PostgresUserContext>();
            services.AddScoped<GerenciadorPerfis>();
            await using var provider = services.BuildServiceProvider();

            await using var primeiro = provider.CreateAsyncScope();
            await using var segundo = provider.CreateAsyncScope();
            var primeiroDb = primeiro.ServiceProvider.GetRequiredService<PostgresUserContext>();
            await primeiroDb.Database.MigrateAsync();
            await primeiro.ServiceProvider.GetRequiredService<GerenciadorPerfis>().CriarPerfisAsync();

            var primeiraConta = await CriarAdministradorAsync(primeiro.ServiceProvider, "primeiro@example.invalid");
            var segundaConta = await CriarAdministradorAsync(segundo.ServiceProvider, "segundo@example.invalid");

            var alteracoes = await Task.WhenAll(
                RebaixarAsync(primeiro.ServiceProvider, primeiraConta),
                RebaixarAsync(segundo.ServiceProvider, segundaConta));
            Assert.Single(alteracoes, alterada => alterada);

            await using var verificacao = provider.CreateAsyncScope();
            var usuarios = verificacao.ServiceProvider.GetRequiredService<UserManager<Users>>();
            Assert.Single(await usuarios.GetUsersInRoleAsync(PerfisAcesso.Administrador));
        }
        finally
        {
            await using var limpar = new NpgsqlCommand($"""DROP SCHEMA "{esquema}" CASCADE""", conexao);
            await limpar.ExecuteNonQueryAsync();
        }
    }

    private static async Task<Users> CriarAdministradorAsync(IServiceProvider services, string email)
    {
        var usuarios = services.GetRequiredService<UserManager<Users>>();
        var conta = new Users { UserName = email, Email = email, EmailConfirmed = true };
        var criada = await usuarios.CreateAsync(conta);
        Assert.True(criada.Succeeded, string.Join(", ", criada.Errors.Select(erro => erro.Description)));
        var gerenciador = services.GetRequiredService<GerenciadorPerfis>();
        Assert.True(await gerenciador.DefinirPerfilAsync(conta, PerfisAcesso.Administrador));
        return conta;
    }

    private static async Task<bool> RebaixarAsync(IServiceProvider services, Users conta)
    {
        try
        {
            var gerenciador = services.GetRequiredService<GerenciadorPerfis>();
            return await gerenciador.DefinirPerfilAsync(conta, PerfisAcesso.Consulta);
        }
        catch (PerfilException erro)
        {
            Assert.Contains("último administrador", erro.Message);
            return false;
        }
    }
}

internal sealed class RequerPostgreSqlAttribute : FactAttribute
{
    public const string VariavelConexao = "VENDAS_TEST_POSTGRES_CONNECTION";

    public RequerPostgreSqlAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(VariavelConexao)))
            Skip = $"Configure {VariavelConexao} com um banco descartável para este teste.";
    }
}
