using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebApi.Domain.Model;
using WebApi.infrastructure;
using WebApi.Contracts;
using WebApi.Infrastructure;

namespace WebApi.Controllers.v1
{
    [Authorize]
    [ApiController]
    [Route("api/v{version:apiVersion}/vendedor")]
    [ApiVersion("1.0")]
    public class VendedorController : ControllerBase
    {
        private readonly Context _db;
        private readonly ILogger<VendedorController> _logger;

        public VendedorController(Context db, ILogger<VendedorController> logger)
        {
            _db = db;
            _logger = logger;
        }

        [HttpGet]
        public async Task<IActionResult> Get(
            [FromQuery] bool incluirInativos = false,
            [FromQuery] int? pagina = null,
            [FromQuery] int? tamanhoPagina = null)
        {
            _logger.LogInformation("Buscando vendedores. Incluir inativos: {IncluirInativos}.", incluirInativos);
            var consulta = _db.Vendedores
                .AsNoTracking()
                .Where(v => incluirInativos || v.Situacao == "Ativo");
            if (!Paginacao.TentarAplicar(consulta, pagina, tamanhoPagina, item => item.Id, out consulta))
                return BadRequest(Paginacao.MensagemLimite);

            var vendedores = await consulta.ToListAsync();

            return Ok(vendedores);
        }


        [HttpGet]
        [Route("{id}")]
        [ProducesResponseType(typeof(VendedorDetalhesResponse), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> Get(long id, CancellationToken cancellationToken)
        {
            _logger.LogInformation("Buscando vendedor {VendedorId}.", id);

            var vendedor = await _db.Vendedores.AsNoTracking()
                .FirstOrDefaultAsync(v => v.Id == id, cancellationToken);

            if (vendedor == null)
                return NotFound("Vendedor inexistente.");

            _logger.LogInformation("Vendedor {VendedorId} retornado.", id);
            return Ok(new VendedorDetalhesResponse(
                vendedor.Id, vendedor.NomeCompleto, vendedor.DocumentoTipo, vendedor.DocumentoNumero,
                vendedor.Telefone, vendedor.Relacionamento, vendedor.Situacao, vendedor.Email,
                DateOnly.FromDateTime(HoraBrasil.ParaBrasil(vendedor.DtInclusao)),
                vendedor.DtExclusao.HasValue ? DateOnly.FromDateTime(HoraBrasil.ParaBrasil(vendedor.DtExclusao.Value)) : null));
        }


        [HttpPost]
        [Authorize(Roles = "Administrador")]
        public async Task<IActionResult> Add(Vendedor vendedor)
        {
            _logger.LogInformation("Adicionando vendedor.");

            if (vendedor == null)
                return BadRequest("Vendedor não pode ser nulo.");

            if (vendedor.DocumentoTipo.Trim().Equals("CPF", StringComparison.OrdinalIgnoreCase)
                && !Cpf.IsValid(vendedor.DocumentoNumero))
                return BadRequest("CPF inválido. Informe 11 dígitos ou use o formato 000.000.000-00.");
            if (!TryNormalizarRelacionamento(vendedor.Relacionamento, out var relacionamento))
                return BadRequest("O relacionamento deve ser Contratado ou Externo.");
            if (!TryNormalizarSituacao(vendedor.Situacao, out var situacao))
                return BadRequest("A situação deve ser Ativo ou Inativo.");

            vendedor.Id = null;
            vendedor.Relacionamento = relacionamento;
            vendedor.Situacao = situacao;
            vendedor.DtExclusao = situacao == "Inativo" ? DateTime.UtcNow : null;

            await _db.Vendedores.AddAsync(vendedor);
            await _db.SaveChangesAsync();

            _logger.LogInformation("Vendedor {VendedorId} adicionado.", vendedor.Id);
            return Ok();
        }

        [HttpPut]
        [Authorize(Roles = "Administrador")]
        public async Task<IActionResult> Update(Vendedor vendedor, [FromQuery] bool preservarSituacao = false)
        {
            _logger.LogInformation("Atualizando vendedor {VendedorId}.", vendedor?.Id);

            if (vendedor == null)
                return BadRequest("Vendedor não pode ser nulo.");

            if (vendedor.DocumentoTipo.Trim().Equals("CPF", StringComparison.OrdinalIgnoreCase)
                && !Cpf.IsValid(vendedor.DocumentoNumero))
                return BadRequest("CPF inválido. Informe 11 dígitos ou use o formato 000.000.000-00.");
            if (!TryNormalizarRelacionamento(vendedor.Relacionamento, out var relacionamento))
                return BadRequest("O relacionamento deve ser Contratado ou Externo.");
            var situacao = string.Empty;
            if (!preservarSituacao && !TryNormalizarSituacao(vendedor.Situacao, out situacao))
                return BadRequest("A situação deve ser Ativo ou Inativo.");

            var vendedorAtual = await _db.Vendedores.FindAsync(vendedor.Id);
            if (vendedorAtual == null)
                return NotFound("Vendedor inexistente.");

            vendedorAtual.NomeCompleto = vendedor.NomeCompleto;
            vendedorAtual.DocumentoTipo = vendedor.DocumentoTipo;
            vendedorAtual.DocumentoNumero = vendedor.DocumentoNumero;
            vendedorAtual.Telefone = vendedor.Telefone;
            vendedorAtual.Relacionamento = relacionamento;
            if (!preservarSituacao)
            {
                vendedorAtual.Situacao = situacao;
                vendedorAtual.DtExclusao = situacao == "Ativo" ? null : vendedorAtual.DtExclusao ?? DateTime.UtcNow;
            }
            vendedorAtual.Email = vendedor.Email;
            vendedorAtual.DtAlteracao = DateTime.UtcNow;

            _db.Vendedores.Update(vendedorAtual);
            await _db.SaveChangesAsync();

            _logger.LogInformation("Vendedor {VendedorId} atualizado.", vendedor.Id);
            return Ok();
        }


        [HttpPatch("{id:long}/status")]
        [Authorize(Roles = "Administrador")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> UpdateStatus(
            long id,
            [FromBody] VendedorStatusRequest request,
            CancellationToken cancellationToken)
        {
            var vendedor = await _db.Vendedores.FindAsync(
                [id],
                cancellationToken);
            if (vendedor == null)
                return NotFound(new { message = "Vendedor inexistente." });

            if (!request.Ativo.HasValue)
                return BadRequest("O campo 'ativo' é obrigatório.");

            var deveFicarAtivo = request.Ativo.Value;
            var estaAtivo = vendedor.Situacao
                .Equals("Ativo", StringComparison.OrdinalIgnoreCase);
            if (deveFicarAtivo == estaAtivo
                && (deveFicarAtivo ? vendedor.DtExclusao == null : vendedor.DtExclusao != null)
                && vendedor.Situacao == (deveFicarAtivo ? "Ativo" : "Inativo"))
                return NoContent();

            vendedor.DtExclusao = deveFicarAtivo ? null : vendedor.DtExclusao ?? DateTime.UtcNow;
            vendedor.DtAlteracao = DateTime.UtcNow;
            vendedor.Situacao = deveFicarAtivo ? "Ativo" : "Inativo";
            await _db.SaveChangesAsync(cancellationToken);

            _logger.LogInformation(
                "Status do vendedor {VendedorId} atualizado para {Status}.",
                id,
                deveFicarAtivo ? "ativo" : "inativo");

            return NoContent();
        }

        [HttpDelete]
        [Authorize(Roles = "Administrador")]
        [Route("{id}")]
        public async Task<IActionResult> Delete(long id)
        {
            _logger.LogInformation("Registrando exclusão lógica do vendedor {VendedorId}.", id);

            var vendedor = await _db.Vendedores.FindAsync(id);

            if (vendedor == null)
                return NotFound("Vendedor inexistente.");

            vendedor.DtExclusao = DateTime.UtcNow;
            vendedor.DtAlteracao = DateTime.UtcNow;
            vendedor.Situacao = "Inativo";
            _db.Vendedores.Update(vendedor);
            await _db.SaveChangesAsync();

            _logger.LogInformation("Exclusão lógica do vendedor {VendedorId} registrada.", id);
            return Ok();
        }

        private static bool TryNormalizarSituacao(string? valor, out string resultado)
        {
            resultado = valor?.Trim().Equals("Ativo", StringComparison.OrdinalIgnoreCase) == true
                ? "Ativo"
                : valor?.Trim().Equals("Inativo", StringComparison.OrdinalIgnoreCase) == true ? "Inativo" : string.Empty;
            return resultado.Length > 0;
        }

        private static bool TryNormalizarRelacionamento(string? valor, out string resultado)
        {
            resultado = valor?.Trim().Equals("Contratado", StringComparison.OrdinalIgnoreCase) == true
                ? "Contratado"
                : valor?.Trim().Equals("Externo", StringComparison.OrdinalIgnoreCase) == true ? "Externo" : string.Empty;
            return resultado.Length > 0;
        }
    }
}
