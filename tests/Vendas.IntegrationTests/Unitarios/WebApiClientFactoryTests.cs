using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WebApp.Data;
using WebApp.Models;
using WebApp.Services;

namespace Vendas.IntegrationTests.Unitarios;

public sealed class WebApiClientFactoryTests
{
    [Fact]
    public async Task UsaIdentidadeECorrelacaoDaRequisicaoAtual()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var accessor = new HttpContextAccessor();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<SqliteUserContext>(options => options.UseSqlite(connection));
        services.AddIdentityCore<Users>().AddEntityFrameworkStores<SqliteUserContext>();
        services.AddHttpClient();
        await using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SqliteUserContext>();
        await db.Database.EnsureCreatedAsync();
        db.Users.AddRange(
            new Users { Id = "usuario-1", FullName = "Um", UserName = "um" },
            new Users { Id = "usuario-2", FullName = "Dois", UserName = "dois" });
        await db.SaveChangesAsync();
        var factory = new WebApiClientFactory(
            scope.ServiceProvider.GetRequiredService<IHttpClientFactory>(),
            new TokenSintetico(),
            scope.ServiceProvider.GetRequiredService<UserManager<Users>>(),
            accessor);

        accessor.HttpContext = Contexto("usuario-1", "correlacao-1");
        using var primeiro = await factory.CreateAsync();
        Assert.Equal("usuario-1", primeiro.DefaultRequestHeaders.Authorization?.Parameter);
        Assert.Equal("correlacao-1", Assert.Single(primeiro.DefaultRequestHeaders.GetValues("X-Correlation-ID")));

        accessor.HttpContext = Contexto("usuario-2", "correlacao-2");
        using var segundo = await factory.CreateAsync();
        Assert.Equal("usuario-2", segundo.DefaultRequestHeaders.Authorization?.Parameter);
        Assert.Equal("correlacao-2", Assert.Single(segundo.DefaultRequestHeaders.GetValues("X-Correlation-ID")));
        Assert.Equal("usuario-1", primeiro.DefaultRequestHeaders.Authorization?.Parameter);

        accessor.HttpContext = Contexto("inexistente", "correlacao-3");
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => factory.CreateAsync());
    }

    private static DefaultHttpContext Contexto(string id, string correlacao)
    {
        var contexto = new DefaultHttpContext();
        contexto.User = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, id)], "teste"));
        contexto.Request.Headers["X-Correlation-ID"] = correlacao;
        return contexto;
    }

    private sealed class TokenSintetico : IJwtTokenService
    {
        public Task<IssuedJwtToken> CreateTokenAsync(Users user) =>
            Task.FromResult(new IssuedJwtToken(user.Id, DateTime.UtcNow.AddMinutes(1)));

        public ClaimsPrincipal? ValidateToken(string token) => throw new NotSupportedException();
    }
}
