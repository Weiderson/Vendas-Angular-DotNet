using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebApp.Models;
using WebApp.Services;
using WebApp.ViewModels;

namespace WebApp.Controllers;

[Authorize(Roles = PerfisAcesso.Administrador)]
public sealed class UsuariosController(
    UserManager<Users> usuarios,
    GerenciadorPerfis gerenciador,
    ILogger<UsuariosController> logger) : Controller
{
    [HttpGet("~/Usuarios/Classico")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Index() => View(await ListarAsync());

    [HttpGet("~/Usuarios")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> React() => View(await ListarAsync());

    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> AlterarPerfil(string id, string perfil) =>
        AlterarPerfilAsync(id, perfil, nameof(Index));

    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> AlterarPerfilReact(string id, string perfil) =>
        AlterarPerfilAsync(id, perfil, nameof(React));

    private async Task<IReadOnlyList<UsuarioPerfilViewModel>> ListarAsync()
    {
        var contas = await usuarios.Users.OrderBy(usuario => usuario.Email).ToListAsync(HttpContext.RequestAborted);
        var lista = new List<UsuarioPerfilViewModel>();
        foreach (var conta in contas)
        {
            var perfis = await usuarios.GetRolesAsync(conta);
            lista.Add(new UsuarioPerfilViewModel(conta.Id, conta.Email ?? "", conta.EmailConfirmed,
                perfis.Contains(PerfisAcesso.Administrador) ? PerfisAcesso.Administrador : PerfisAcesso.Consulta));
        }
        return lista;
    }

    private async Task<IActionResult> AlterarPerfilAsync(string id, string perfil, string destino)
    {
        if (string.IsNullOrWhiteSpace(id) || perfil is not (PerfisAcesso.Administrador or PerfisAcesso.Consulta))
            return BadRequest("Dados de perfil inválidos.");
        var conta = await usuarios.FindByIdAsync(id);
        if (conta == null)
            return NotFound();
        try
        {
            var alterado = await gerenciador.DefinirPerfilAsync(conta, perfil);
            TempData["PerfilSemAlteracao"] = !alterado;
            TempData["PerfilMensagem"] = alterado
                ? "Perfil atualizado. A conta precisará entrar novamente."
                : "A conta já possui esse perfil.";
        }
        catch (PerfilException ex)
        {
            logger.LogWarning(ex, "Não foi possível alterar o perfil de uma conta.");
            TempData["PerfilErro"] = ex.Message;
        }
        return RedirectToAction(destino);
    }
}
