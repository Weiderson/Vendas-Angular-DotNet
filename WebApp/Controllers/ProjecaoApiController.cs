using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WebApp.Models;
using WebApp.Services;

namespace WebApp.Controllers;

[Authorize]
public sealed class ProjecaoApiController(
    ProjecaoApiService service,
    WebApiClientSettings settings,
    ILogger<ProjecaoApiController> logger) : Controller
{
    [HttpGet("~/Metas")]
    public IActionResult React() => View();

    [HttpGet]
    public async Task<IActionResult> Index(int? ano)
    {
        try
        {
            ViewData["AnoSelecionado"] = ano is >= 1000 and <= 9998 ? ano : null;
            return View(await service.ListarAsync(HttpContext.RequestAborted));
        }
        catch (Exception ex) when (IsApiError(ex))
        {
            logger.LogError(ex, "Não foi possível carregar as projeções da API.");
            if (ex is UnauthorizedAccessException)
                return Unauthorized();
            return View("ErroAPI", new ErroAPIViewModel
            {
                Erro = true,
                Mensagem = "Não foi possível carregar as projeções da API.",
                StatusCode = StatusCodes.Status502BadGateway,
                Url = new Uri(settings.BaseAddress, "api/v1/projecao").ToString(),
                Site = "API Web"
            });
        }
    }

    [HttpGet]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Listar()
    {
        try
        {
            return Json(await service.ListarAsync(HttpContext.RequestAborted));
        }
        catch (Exception ex) when (IsApiError(ex))
        {
            return ApiError(ex, "Não foi possível atualizar a lista de projeções.");
        }
    }

    [HttpPost]
    [Authorize(Roles = PerfisAcesso.Administrador)]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> Criar(int ano, long valor) => SalvarAsync(ano, valor, false);

    [HttpPut]
    [Authorize(Roles = PerfisAcesso.Administrador)]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> Editar(int ano, long valor) => SalvarAsync(ano, valor, true);

    [HttpPost("/Metas/{ano:int}/Previa")]
    [Authorize(Roles = PerfisAcesso.Administrador)]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> PreverRateio(int ano, [FromBody] RateioMetaInput? input) =>
        DistribuirAsync(ano, input, salvar: false);

    [HttpPut("/Metas/{ano:int}/Rateio")]
    [Authorize(Roles = PerfisAcesso.Administrador)]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> SalvarRateio(int ano, [FromBody] RateioMetaInput? input) =>
        DistribuirAsync(ano, input, salvar: true);

    private async Task<IActionResult> DistribuirAsync(int ano, RateioMetaInput? input, bool salvar)
    {
        if (!ModelState.IsValid || input is null)
            return BadRequest(new { message = "Confira o ano, a meta geral e o acréscimo." });

        if (salvar && input.Editar && string.IsNullOrEmpty(input.Versao))
            return Conflict(new { message = "Recarregue a página antes de salvar a meta." });

        try
        {
            var (rateio, status, mensagem) = await service.DistribuirAsync(ano, input, salvar, HttpContext.RequestAborted);
            return rateio != null
                ? Ok(rateio)
                : StatusCode((int)status, new { message = mensagem ?? "Não foi possível calcular a meta." });
        }
        catch (Exception ex) when (IsApiError(ex))
        {
            return ApiError(ex, "Não foi possível confirmar o rateio. Confira a meta antes de tentar novamente.");
        }
    }

    private async Task<IActionResult> SalvarAsync(int ano, long valor, bool editar)
    {
        if (!ModelState.IsValid || ano is < 1000 or > 9998
            || valor is <= 0 or > int.MaxValue)
            return BadRequest(new { message = "Informe um ano válido e uma meta inteira entre 1 e 2.147.483.647." });

        try
        {
            if (editar)
                await service.SalvarMetaAsync(ano, valor, HttpContext.RequestAborted);
            else
                await service.CriarMetaAsync(ano, valor, HttpContext.RequestAborted);
            return Ok(new { message = editar ? "Meta atualizada com sucesso." : "Meta cadastrada com sucesso." });
        }
        catch (Exception ex) when (IsApiError(ex))
        {
            if (editar && ex is HttpRequestException { StatusCode: HttpStatusCode.NotFound })
            {
                logger.LogWarning(ex, "A projeção não existe mais. Atualize a lista.");
                return Conflict(new { message = "A projeção não existe mais. Atualize a lista." });
            }
            if (ex is HttpRequestException { StatusCode: HttpStatusCode.BadRequest or HttpStatusCode.Conflict })
                return ApiError(ex, "Já existe uma projeção para este ano ou ocorreu um conflito. Atualize a lista.");
            return ApiError(ex, "Não foi possível confirmar a gravação. Confira a meta antes de tentar novamente.");
        }
    }

    private bool IsApiError(Exception ex) =>
        ex is HttpRequestException or UnauthorizedAccessException or InvalidDataException or JsonException
        || ex is TaskCanceledException && !HttpContext.RequestAborted.IsCancellationRequested;

    private IActionResult ApiError(Exception ex, string message)
    {
        logger.LogWarning(ex, "{Message}", message);
        if (ex is UnauthorizedAccessException)
            return Unauthorized(new { message });
        if (ex is HttpRequestException { StatusCode: HttpStatusCode.BadRequest or HttpStatusCode.Conflict })
            return Conflict(new { message });
        return StatusCode(
            ex is TaskCanceledException ? StatusCodes.Status504GatewayTimeout : StatusCodes.Status502BadGateway,
            new { message });
    }
}
