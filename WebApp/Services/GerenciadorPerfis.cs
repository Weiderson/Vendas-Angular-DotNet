using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using System.Data;
using WebApp.Data;
using WebApp.Models;

namespace WebApp.Services;

public sealed class GerenciadorPerfis(
    UserContext db,
    UserManager<Users> usuarios,
    RoleManager<IdentityRole> perfis)
{
    public async Task<bool> ExisteAdministradorAsync()
    {
        var nomeNormalizado = perfis.NormalizeKey(PerfisAcesso.Administrador);
        return await (from vinculo in db.UserRoles
                      join perfil in db.Roles on vinculo.RoleId equals perfil.Id
                      where perfil.NormalizedName == nomeNormalizado
                      select vinculo.UserId).AnyAsync();
    }

    public async Task CriarPerfisAsync()
    {
        foreach (var nome in new[] { PerfisAcesso.Administrador, PerfisAcesso.Consulta })
        {
            if (!await perfis.RoleExistsAsync(nome))
                ExigirSucesso(await perfis.CreateAsync(new IdentityRole(nome)));
        }
    }

    public async Task<bool> DefinirPerfilAsync(Users usuario, string perfil, bool primeiroAdministrador = false)
    {
        if (perfil is not (PerfisAcesso.Administrador or PerfisAcesso.Consulta))
            throw new PerfilException("Perfil inválido.");
        if (perfil == PerfisAcesso.Administrador && !usuario.EmailConfirmed)
            throw new PerfilException("A conta precisa ter o e-mail confirmado para ser administradora.");

        var usaPostgres = db.Database.IsNpgsql();
        await using var transacao = usaPostgres
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted)
            : await db.Database.BeginTransactionAsync();
        if (usaPostgres)
        {
            // Travamos o perfil antes da contagem para impedir que duas alterações removam o último administrador.
            var nomeNormalizado = perfis.NormalizeKey(PerfisAcesso.Administrador);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                SELECT 1 FROM "AspNetRoles"
                WHERE "NormalizedName" = {nomeNormalizado}
                FOR UPDATE
                """);
        }
        var administradores = await usuarios.GetUsersInRoleAsync(PerfisAcesso.Administrador);
        var atual = await usuarios.GetRolesAsync(usuario);
        if (primeiroAdministrador && administradores.Count != 0)
            throw new PerfilException("Já existe um administrador. Use a tela de gerenciamento de usuários.");
        if (perfil == PerfisAcesso.Consulta && atual.Contains(PerfisAcesso.Administrador)
            && administradores.Count <= 1)
            throw new PerfilException("Não é possível remover o último administrador.");
        if (atual.Count == 1 && atual.Contains(perfil))
        {
            await transacao.CommitAsync();
            return false;
        }

        foreach (var nome in new[] { PerfisAcesso.Administrador, PerfisAcesso.Consulta })
        {
            if (atual.Contains(nome) && nome != perfil)
                ExigirSucesso(await usuarios.RemoveFromRoleAsync(usuario, nome));
        }
        if (!atual.Contains(perfil))
            ExigirSucesso(await usuarios.AddToRoleAsync(usuario, perfil));
        ExigirSucesso(await usuarios.UpdateSecurityStampAsync(usuario));
        await transacao.CommitAsync();
        return true;
    }

    private static void ExigirSucesso(IdentityResult resultado)
    {
        if (!resultado.Succeeded)
            throw new InvalidOperationException(string.Join(" ", resultado.Errors.Select(erro => erro.Description)));
    }
}

public sealed class PerfilException(string message) : Exception(message);
