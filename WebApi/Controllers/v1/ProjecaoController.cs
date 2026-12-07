using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Globalization;
using WebApi.Domain.Model;
using WebApi.infrastructure;
using WebApi.Infrastructure;

namespace WebApi.Controllers.v1
{
    [Authorize]
    [ApiController]
    [Route("api/v{version:apiVersion}/projecao")]
    [ApiVersion("1.0")]
    public partial class ProjecaoController : ControllerBase
    {
        private readonly Context _db;
        private readonly ILogger<ProjecaoController> _logger;

        public ProjecaoController(Context db, ILogger<ProjecaoController> logger)
        {
            _db = db;
            _logger = logger;
        }

        [HttpGet]
        public async Task<IActionResult> Get(
            [FromQuery] int? pagina = null,
            [FromQuery] int? tamanhoPagina = null)
        {
            _logger.LogInformation("Buscando projeções.");
            var consulta = _db.Projecoes.AsNoTracking().Where(p => p.DtExclusao == null);
            if (!Paginacao.TentarAplicar(consulta, pagina, tamanhoPagina, item => item.Id, out consulta))
                return BadRequest(Paginacao.MensagemLimite);

            var projecoes = await consulta.ToListAsync();

            _logger.LogInformation("Retornando {QuantidadeProjecoes} projeções.", projecoes.Count);
            return Ok(projecoes);
        }


        [HttpGet]
        [Route("{id}")]
        public async Task<IActionResult> Get(long id)
        {
            _logger.LogInformation("Buscando projeção {ProjecaoId}.", id);
            var projecao = await _db.Projecoes.FirstOrDefaultAsync(p => p.Id == id && p.DtExclusao == null);

            if (projecao == null)
                return NotFound("Projeção inexistente.");

            _logger.LogInformation("Projeção {ProjecaoId} retornada.", id);
            return Ok(projecao);
        }

        [HttpGet("ano/{ano:int}")]
        public async Task<IActionResult> GetByYear(int ano, CancellationToken cancellationToken)
        {
            if (ano is < 1000 or > 9998)
                return BadRequest("Ano inválido.");

            var anoTexto = ano.ToString(CultureInfo.InvariantCulture);
            var projecao = await _db.Projecoes.AsNoTracking()
                .FirstOrDefaultAsync(p => p.Ano == anoTexto && p.DtExclusao == null, cancellationToken);

            return Ok(new { ano = anoTexto, existe = projecao != null, valor = projecao?.Valor });
        }

        [HttpPut("ano/{ano:int}")]
        [Authorize(Roles = "Administrador")]
        public async Task<IActionResult> SaveByYear(
            int ano, [FromBody] MetaAnualRequest request, CancellationToken cancellationToken)
        {
            if (ano is < 1000 or > 9998 || request.Valor is <= 0 or > int.MaxValue)
                return BadRequest("Informe um ano válido e uma meta inteira entre 1 e 2.147.483.647.");

            var anoTexto = ano.ToString(CultureInfo.InvariantCulture);
            var projecao = await _db.Projecoes.SingleOrDefaultAsync(p => p.Ano == anoTexto, cancellationToken);
            if (projecao is null)
                return NotFound("Projeção inexistente.");
            if (projecao.DtExclusao != null)
                return Conflict("Já existe uma projeção excluída para este ano.");

            AtualizarValor(projecao, request.Valor);
            return await GravarAsync(cancellationToken) ?? NoContent();
        }

        public sealed class MetaAnualRequest
        {
            public long Valor { get; set; }
        }


        [HttpPost]
        [Authorize(Roles = "Administrador")]
        public async Task<IActionResult> Add(Projecao projecao)
        {
            _logger.LogInformation("Adicionando projeção.");

            if (projecao == null)
                return BadRequest("Projeção não pode ser nula.");

            if (!AnoValido(projecao.Ano) || projecao.Valor is <= 0 or > int.MaxValue)
                return BadRequest("Informe um ano entre 1000 e 9998 e uma meta inteira entre 1 e 2.147.483.647.");

            var projecaoExistente = await _db.Projecoes
                .FirstOrDefaultAsync(p => p.Ano == projecao.Ano);
            if (projecaoExistente != null)
            {
                if (projecaoExistente.DtExclusao != null)
                    return Conflict("Já existe uma projeção excluída para este ano.");
                return BadRequest($"Já existe uma projeção para o ano {projecao.Ano}.");
            }

            projecao.Id = null;
            projecao.DtAlteracao = null;
            projecao.DtExclusao = null;

            await _db.Projecoes.AddAsync(projecao);
            try
            {
                await _db.SaveChangesAsync();
            }
            catch (DbUpdateException ex) when (DatabaseConstraints.IsUniqueViolation(ex))
            {
                _logger.LogWarning(ex, "Conflito ao cadastrar a projeção do ano {Ano}.", projecao.Ano);
                return Conflict("Já existe uma projeção para este ano.");
            }

            _logger.LogInformation("Projeção {ProjecaoId} adicionada.", projecao.Id);
            return Ok();
        }

        [HttpPut]
        [Authorize(Roles = "Administrador")]
        public async Task<IActionResult> Update(Projecao projecao)
        {
            _logger.LogInformation("Atualizando projeção {ProjecaoId}.", projecao?.Id);

            if (projecao == null)
                return BadRequest("Projeção não pode ser nula.");

            if (!AnoValido(projecao.Ano) || projecao.Valor is <= 0 or > int.MaxValue)
                return BadRequest("Informe um ano entre 1000 e 9998 e uma meta inteira entre 1 e 2.147.483.647.");

            var projecaoAtual = await _db.Projecoes.FindAsync(projecao.Id);
            if (projecaoAtual == null || projecaoAtual.DtExclusao != null)
                return NotFound("Projeção inexistente.");

            if (projecaoAtual.RateioJson != null && projecaoAtual.Ano != projecao.Ano)
                return Conflict("O ano de um rateio salvo não pode ser alterado.");
            projecaoAtual.Ano = projecao.Ano;
            AtualizarValor(projecaoAtual, projecao.Valor);
            return await GravarAsync() ?? Ok();
        }

        private static bool AnoValido(string? ano) =>
            ano is { Length: 4 }
            && int.TryParse(ano, NumberStyles.None, CultureInfo.InvariantCulture, out var numero)
            && numero is >= 1000 and <= 9998;


        [HttpDelete]
        [Authorize(Roles = "Administrador")]
        [Route("{id}")]
        public async Task<IActionResult> Delete(long id)
        {
            _logger.LogInformation("Inativando projeção {ProjecaoId}.", id);

            var projecao = await _db.Projecoes.FindAsync(id);

            if (projecao == null || projecao.DtExclusao != null)
                return NotFound("Projeção inexistente.");

            projecao.DtExclusao = DateTime.UtcNow;
            _db.Projecoes.Update(projecao);
            await _db.SaveChangesAsync();

            _logger.LogInformation("Projeção {ProjecaoId} inativada.", id);
            return Ok();
        }

    }
}
