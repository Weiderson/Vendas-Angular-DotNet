using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json;
using System.Net;
using WebApp.Models;
using WebApp.Model;
using WebApp.Services;
using WebApp.ViewModels;

namespace WebApp.Controllers
{
    [Authorize]
    public class VendaApiController : Controller
    {
        private readonly ILogger<VendaApiController> _logger;
        private readonly Uri _apiBaseAddress;
        private readonly IVendaApiService _vendaApiService;

        public VendaApiController(
            WebApiClientSettings webApiClientSettings,
            ILogger<VendaApiController> logger,
            IVendaApiService vendaApiService)
        {
            _logger = logger;
            _apiBaseAddress = webApiClientSettings.BaseAddress;
            _vendaApiService = vendaApiService;
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            try
            {
                var vendas = await _vendaApiService.ObterVendasAsync(
                    HttpContext.RequestAborted);
                return View(vendas);
            }
            catch (UnauthorizedAccessException ex)
            {
                _logger.LogWarning(ex, "A conta autenticada não foi encontrada.");
                return Unauthorized();
            }
            catch (HttpRequestException ex)
            {
                _logger.LogError(ex, "A API de vendas está indisponível.");
                return View(
                    "ErroAPI",
                    new ErroAPIViewModel
                    {
                        Erro = true,
                        Mensagem = "A API está indisponível no momento.",
                        StatusCode = (int)HttpStatusCode.BadGateway,
                        Url = new Uri(_apiBaseAddress, "api/v1/venda").ToString(),
                        Site = "API Web"
                    });
            }
            catch (InvalidDataException ex)
            {
                _logger.LogError(ex, "A API de vendas retornou dados inválidos.");
                return View(
                    "ErroAPI",
                    new ErroAPIViewModel
                    {
                        Erro = true,
                        Mensagem = "A API retornou uma resposta inválida.",
                        StatusCode = (int)HttpStatusCode.InternalServerError,
                        Url = _apiBaseAddress.ToString(),
                        Site = "API Web"
                    });
            }
            catch (JsonException ex)
            {
                _logger.LogError(ex, "Não foi possível interpretar a resposta da API de vendas.");
                return View(
                    "ErroAPI",
                    new ErroAPIViewModel
                    {
                        Erro = true,
                        Mensagem = "A resposta da API não pôde ser processada.",
                        StatusCode = (int)HttpStatusCode.BadGateway,
                        Url = new Uri(_apiBaseAddress, "api/v1/venda").ToString(),
                        Site = "API Web"
                    });
            }
        }

        [HttpGet("~/Vendas/Comparacao")]
        public IActionResult React() => View();

        [HttpGet("~/Vendas")]
        public IActionResult Angular() => View();

        [HttpGet]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> DadosVendasReact()
        {
            try
            {
                var vendas = await _vendaApiService.ObterVendasAsync(HttpContext.RequestAborted);
                return Json(ToSaleRows(vendas));
            }
            catch (UnauthorizedAccessException ex)
            {
                _logger.LogWarning(ex, "A conta autenticada não foi encontrada.");
                return Unauthorized();
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidDataException or JsonException
                || ex is TaskCanceledException && !HttpContext.RequestAborted.IsCancellationRequested)
            {
                _logger.LogWarning(ex, "Não foi possível carregar a lista de vendas.");
                return StatusCode(StatusCodes.Status502BadGateway, new { message = "Não foi possível carregar as vendas." });
            }
        }

        [HttpGet]
        public async Task<IActionResult> VendedoresAtivos()
        {
            var vendedores = await _vendaApiService.ObterVendedoresAtivosAsync(
                HttpContext.RequestAborted);
            return Json(vendedores);
        }

        [HttpPost]
        [Authorize(Roles = PerfisAcesso.Administrador)]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> CreateSale(Venda venda) => CriarVendaAsync(venda);

        [HttpPost]
        [Authorize(Roles = PerfisAcesso.Administrador)]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> CriarReact([FromBody] Venda? venda) => CriarVendaAsync(venda);

        private async Task<IActionResult> CriarVendaAsync(Venda? venda)
        {
            if (venda is null || !ModelState.IsValid)
            {
                return BadRequest(new { message = "Dados da venda inválidos." });
            }

            try
            {
                await _vendaApiService.CriarVendaAsync(
                    venda,
                    HttpContext.RequestAborted);
                return await AtualizarListaAposOperacaoAsync();
            }
            catch (HttpRequestException ex)
            {
                _logger.LogWarning(ex, "Não foi possível criar a venda.");
                return StatusCode(
                    ex.StatusCode == HttpStatusCode.BadRequest
                        ? StatusCodes.Status400BadRequest
                        : StatusCodes.Status502BadGateway,
                    new { message = ex.StatusCode == HttpStatusCode.BadRequest
                        ? ex.Message : "Não foi possível confirmar o cadastro. Confira a lista antes de tentar novamente." });
            }
            catch (TaskCanceledException ex) when (!HttpContext.RequestAborted.IsCancellationRequested)
            {
                _logger.LogWarning(ex, "Não foi possível confirmar o cadastro da venda.");
                return StatusCode(StatusCodes.Status504GatewayTimeout,
                    new { message = "Não foi possível confirmar o cadastro. Confira a lista antes de tentar novamente." });
            }
        }

        [HttpPut]
        [Authorize(Roles = PerfisAcesso.Administrador)]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> UpdateSale(Venda venda) => AtualizarVendaAsync(venda);

        [HttpPut]
        [Authorize(Roles = PerfisAcesso.Administrador)]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> EditarReact([FromBody] Venda? venda) => AtualizarVendaAsync(venda);

        private async Task<IActionResult> AtualizarVendaAsync(Venda? venda)
        {
            if (venda is null || !ModelState.IsValid)
            {
                return BadRequest(new { message = "Dados da venda inválidos." });
            }

            try
            {
                await _vendaApiService.AtualizarVendaAsync(
                    venda,
                    HttpContext.RequestAborted);
                return await AtualizarListaAposOperacaoAsync();
            }
            catch (HttpRequestException ex)
            {
                _logger.LogWarning(ex, "Não foi possível atualizar a venda {VendaId}.", venda.Id);
                return StatusCode(
                    ex.StatusCode == HttpStatusCode.BadRequest
                        ? StatusCodes.Status400BadRequest
                        : StatusCodes.Status502BadGateway,
                    new { message = ex.Message });
            }
        }

        [HttpDelete]
        [Authorize(Roles = PerfisAcesso.Administrador)]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteSale(long id)
        {
            try
            {
                await _vendaApiService.ExcluirVendaAsync(
                    id,
                    HttpContext.RequestAborted);
                return await AtualizarListaAposOperacaoAsync();
            }
            catch (HttpRequestException ex)
            {
                _logger.LogWarning(ex, "Não foi possível excluir a venda {VendaId}.", id);
                return StatusCode(
                    StatusCodes.Status502BadGateway,
                    new { message = ex.Message });
            }
        }

        // A operação já foi concluída. Se a lista falhar, só pedimos que a tela seja atualizada.
        private async Task<IActionResult> AtualizarListaAposOperacaoAsync()
        {
            try
            {
                var vendas = await _vendaApiService.ObterVendasAsync(HttpContext.RequestAborted);
                return Json(ToSaleRows(vendas));
            }
            catch (Exception ex) when (ex is HttpRequestException or UnauthorizedAccessException or InvalidDataException or JsonException
                || ex is TaskCanceledException && !HttpContext.RequestAborted.IsCancellationRequested)
            {
                _logger.LogWarning(ex, "A operação foi concluída, mas a lista de vendas não foi atualizada.");
                return Json(new
                {
                    operacaoConcluida = true,
                    message = "A operação foi concluída, mas a lista não pôde ser atualizada. Recarregue a página."
                });
            }
        }

        private static object[] ToSaleRows(IReadOnlyList<VendaVM> vendas)
        {
            return vendas
                .Select(venda => new
                {
                    id = venda.Id,
                    descricao = venda.Descricao,
                    valor = venda.Valor,
                    valorCurrency = venda.ValorCurrency,
                    vendedorNome = venda.VendedorNome,
                    grupoVendedor = venda.GrupoVendedor,
                    vendedorId = venda.VendedorId,
                    dtInclusao = venda.DtInclusao,
                    dtInclusaoStr = venda.DtInclusaoStr
                })
                .Cast<object>()
                .ToArray();
        }
    }
}
