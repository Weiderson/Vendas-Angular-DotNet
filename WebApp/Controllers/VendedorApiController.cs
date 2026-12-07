using System.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json;
using WebApp.Models;
using WebApp.Services;
using WebApp.ViewModels;

namespace WebApp.Controllers;

[Authorize]
public sealed class VendedorApiController(
    VendedorApiService service,
    WebApiClientSettings settings,
    ILogger<VendedorApiController> logger) : Controller
{
    [HttpGet("~/Vendedores")]
    public IActionResult React() => View();

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        try
        {
            return View(await service.ObterAsync(HttpContext.RequestAborted));
        }
        catch (UnauthorizedAccessException ex)
        {
            logger.LogWarning(ex, "Não foi possível autenticar a conta.");
            return Unauthorized();
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidDataException
            || ex is TaskCanceledException && !HttpContext.RequestAborted.IsCancellationRequested)
        {
            logger.LogError(ex, "Não foi possível carregar os vendedores da API.");
            return View("ErroAPI", new ErroAPIViewModel
            {
                Erro = true,
                Mensagem = "Não foi possível carregar os vendedores da API.",
                StatusCode = StatusCodes.Status502BadGateway,
                Url = new Uri(settings.BaseAddress, "api/v1/vendedor").ToString(),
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
            return Json(await service.ObterAsync(HttpContext.RequestAborted));
        }
        catch (UnauthorizedAccessException ex)
        {
            logger.LogWarning(ex, "Não foi possível autenticar a conta.");
            return Unauthorized(new { message = "A sessão não é válida." });
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidDataException
            || ex is TaskCanceledException && !HttpContext.RequestAborted.IsCancellationRequested)
        {
            logger.LogError(ex, "Não foi possível atualizar a lista de vendedores.");
            return StatusCode(StatusCodes.Status502BadGateway, new { message = "Não foi possível atualizar a lista de vendedores." });
        }
    }

    [HttpGet]
    public async Task<IActionResult> Details(long id)
    {
        if (id <= 0)
            return BadRequest();

        try
        {
            var vendedor = await service.ObterPorIdAsync(id, HttpContext.RequestAborted);
            if (vendedor == null)
                return NotFound();

            var foto = await service.ObterFotoAsync(id, HttpContext.RequestAborted);
            if (foto != null)
                ViewBag.Base64String = $"data:{foto.TipoArquivo};base64,{Convert.ToBase64String(foto.ConteudoArquivo)}";
            if (Request.Headers.Accept.Any(valor => valor?.Contains("application/json", StringComparison.OrdinalIgnoreCase) == true))
                return Json(new { vendedor, imagem = ViewBag.Base64String as string });
            return PartialView(vendedor);
        }
        catch (UnauthorizedAccessException ex)
        {
            logger.LogWarning(ex, "Não foi possível autenticar a conta.");
            return Unauthorized();
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidDataException
            || ex is TaskCanceledException && !HttpContext.RequestAborted.IsCancellationRequested)
        {
            logger.LogError(ex, "Não foi possível carregar os detalhes do vendedor {VendedorId}.", id);
            return StatusCode(StatusCodes.Status502BadGateway, "Não foi possível carregar os detalhes do vendedor.");
        }
    }

    [HttpPost]
    [Authorize(Roles = PerfisAcesso.Administrador)]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> Criar(VendedorApiInput vendedor)
    {
        if (!ModelState.IsValid)
            return Task.FromResult<IActionResult>(BadRequest(new { message = "Verifique os dados do vendedor." }));
        return ExecutarAsync(() => service.SalvarAsync(vendedor, false, HttpContext.RequestAborted));
    }

    [HttpPut]
    [Authorize(Roles = PerfisAcesso.Administrador)]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> Editar(VendedorApiInput vendedor)
    {
        if (!ModelState.IsValid || vendedor.Id is null or <= 0)
            return Task.FromResult<IActionResult>(BadRequest(new { message = "Verifique os dados do vendedor." }));
        return ExecutarAsync(() => service.SalvarAsync(vendedor, true, HttpContext.RequestAborted));
    }

    [HttpDelete]
    [Authorize(Roles = PerfisAcesso.Administrador)]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> Excluir(long id)
    {
        if (id <= 0)
            return Task.FromResult<IActionResult>(BadRequest(new { message = "Vendedor inválido." }));
        return ExecutarAsync(() => service.ExcluirAsync(id, HttpContext.RequestAborted));
    }

    [HttpGet]
    public async Task<IActionResult> Foto(long vendedorId)
    {
        if (vendedorId <= 0)
            return BadRequest(new { message = "Vendedor inválido." });

        try
        {
            var foto = await service.ObterFotoAsync(vendedorId, HttpContext.RequestAborted);
            return Json(new
            {
                fotoId = foto?.Id,
                imagem = foto == null ? null : $"data:{foto.TipoArquivo};base64,{Convert.ToBase64String(foto.ConteudoArquivo)}"
            });
        }
        catch (UnauthorizedAccessException ex)
        {
            logger.LogWarning(ex, "Não foi possível autenticar a conta.");
            return Unauthorized(new { message = "A sessão não é válida." });
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidDataException
            || ex is TaskCanceledException && !HttpContext.RequestAborted.IsCancellationRequested)
        {
            logger.LogError(ex, "Não foi possível carregar a foto do vendedor {VendedorId}.", vendedorId);
            return StatusCode(StatusCodes.Status502BadGateway, new { message = "Não foi possível carregar a foto do vendedor." });
        }
    }

    [HttpPost]
    [Authorize(Roles = PerfisAcesso.Administrador)]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(5_500_000)]
    [RequestFormLimits(MultipartBodyLengthLimit = 5_500_000)]
    public Task<IActionResult> SalvarFoto(long vendedorId, long? fotoId, IFormFile? file)
    {
        if (vendedorId <= 0 || fotoId is <= 0 || file == null || file.Length == 0)
            return Task.FromResult<IActionResult>(BadRequest(new { message = "Selecione uma imagem para um vendedor válido." }));
        if (file.Length > 5 * 1024 * 1024)
            return Task.FromResult<IActionResult>(StatusCode(StatusCodes.Status413PayloadTooLarge, new { message = "O arquivo não pode exceder 5 MiB." }));
        if (!string.Equals(file.ContentType, "image/png", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(file.ContentType, "image/jpeg", StringComparison.OrdinalIgnoreCase))
            return Task.FromResult<IActionResult>(BadRequest(new { message = "Apenas arquivos PNG ou JPEG são permitidos." }));
        return ExecutarAsync(() => service.SalvarFotoAsync(vendedorId, fotoId, file, HttpContext.RequestAborted), "Foto ou vendedor não encontrado.");
    }

    [HttpDelete]
    [Authorize(Roles = PerfisAcesso.Administrador)]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> ExcluirFoto(long fotoId)
    {
        if (fotoId <= 0)
            return Task.FromResult<IActionResult>(BadRequest(new { message = "Foto inválida." }));
        return ExecutarAsync(() => service.ExcluirFotoAsync(fotoId, HttpContext.RequestAborted), "Foto não encontrada.");
    }

    private async Task<IActionResult> ExecutarAsync(Func<Task> operacao, string mensagemNaoEncontrado = "Vendedor não encontrado.")
    {
        try
        {
            await operacao();
            return Ok(new { message = "Operação concluída." });
        }
        catch (UnauthorizedAccessException ex)
        {
            logger.LogWarning(ex, "Não foi possível autenticar a conta.");
            return Unauthorized(new { message = "A sessão não é válida." });
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning(ex, "A operação de vendedor falhou.");
            return ex.StatusCode switch
            {
                HttpStatusCode.Conflict => Conflict(new { message = ex.Message }),
                HttpStatusCode.NotFound => NotFound(new { message = mensagemNaoEncontrado }),
                HttpStatusCode.BadRequest => BadRequest(new { message = ex.Message }),
                HttpStatusCode.RequestEntityTooLarge => StatusCode(StatusCodes.Status413PayloadTooLarge, new { message = ex.Message }),
                _ => StatusCode(StatusCodes.Status502BadGateway, new { message = "Não foi possível acessar a API de vendedores." })
            };
        }
        catch (TaskCanceledException ex) when (!HttpContext.RequestAborted.IsCancellationRequested)
        {
            logger.LogWarning(ex, "A API de vendedores excedeu o tempo limite.");
            return StatusCode(StatusCodes.Status504GatewayTimeout, new { message = "A API demorou para responder. Confira a lista antes de tentar novamente." });
        }
    }
}
