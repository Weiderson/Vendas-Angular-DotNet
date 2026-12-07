using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Globalization;
using WebApi.Application.ViewModel;
using WebApi.Domain.Model;
using WebApi.infrastructure;
using WebApi.Infrastructure;

namespace WebApi.Controllers.v1
{
    [Authorize]
    [ApiController]
    [Route("api/v{version:apiVersion}/venda")]
    [ApiVersion("1.0")]
    public class VendaController : ControllerBase
    {
        private readonly Context _db;
        private readonly ILogger<VendaController> _logger;

        public VendaController(Context db, ILogger<VendaController> logger)
        {
            _db = db;
            _logger = logger;
        }

        [HttpGet]
        public async Task<IActionResult> Get(
            [FromQuery] int? pagina = null,
            [FromQuery] int? tamanhoPagina = null)
        {
            _logger.LogInformation("Buscando vendas.");
            var consulta = from v in _db.Vendas
                           join vendedor in _db.Vendedores on v.VendedorId equals vendedor.Id
                           where v.DtExclusao == null
                           select new VendaVM
                                {
                                    Id = v.Id,
                                    Descricao = v.Descricao,
                                    Valor = v.Valor,
                                    VendedorNome = vendedor.NomeCompleto,
                                    GrupoVendedor = vendedor.Relacionamento == "Contratado" ? "Interno" : vendedor.Relacionamento,
                                    VendedorId = v.VendedorId,
                                    DtInclusao = v.DtInclusao,
                                    DtAlteracao = v.DtAlteracao,
                                    DtExclusao = v.DtExclusao
                                };
            if (!Paginacao.TentarAplicar(consulta, pagina, tamanhoPagina, item => item.Id, out consulta))
                return BadRequest(Paginacao.MensagemLimite);

            var vendas = await consulta.AsNoTracking().ToListAsync();

            _logger.LogInformation("Retornando {QuantidadeVendas} vendas.", vendas.Count);
            return Ok(vendas);
        }


        [HttpGet]
        [Route("{id}")]
        public async Task<IActionResult> Get(long id)
        {
            _logger.LogInformation("Buscando venda {VendaId}.", id);
            var venda = await _db.Vendas.FirstOrDefaultAsync(v => v.Id == id);

            if (venda == null)
                return NotFound("Venda inexistente.");
            if (venda.DtExclusao.HasValue)
                return NotFound("Venda inexistente.");

            _logger.LogInformation("Venda {VendaId} retornada.", id);
            return Ok(venda);
        }


        [HttpPost]
        [Authorize(Roles = "Administrador")]
        public async Task<IActionResult> Add(Venda venda)
        {
            _logger.LogInformation("Adicionando venda.");

            if (venda == null)
                return BadRequest("Venda não pode ser nula.");
            if (IsFutureSaleDate(venda.DtInclusao))
                return BadRequest("A data da venda não pode ser futura.");

            var vendedor = await _db.Vendedores
                .FirstOrDefaultAsync(v => v.Id == venda.VendedorId);
            if (vendedor == null)
                return NotFound("Vendedor inexistente.");

            if (venda.Valor <= 0)
                return BadRequest("O valor da venda deve ser maior que zero.");
            if (vendedor.Situacao != "Ativo")
                return BadRequest("Somente vendedores ativos podem receber novas vendas.");
            if (string.IsNullOrWhiteSpace(venda.Descricao))
                return BadRequest("A descrição da venda é obrigatória.");

            venda.Id = null;
            venda.DtAlteracao = null;
            venda.DtExclusao = null;
            if (venda.DtInclusao == default)
                venda.DtInclusao = DateTime.UtcNow;
            venda.DtInclusao = HoraBrasil.ParaDataComercial(venda.DtInclusao);

            await _db.Vendas.AddAsync(venda);
            try
            {
                await _db.SaveChangesAsync();
            }
            catch (DbUpdateException ex) when (DatabaseConstraints.IsForeignKeyViolation(ex))
            {
                _logger.LogWarning(ex, "O vendedor {VendedorId} foi removido durante o cadastro da venda.", venda.VendedorId);
                return Conflict("O vendedor não está mais disponível para esta venda.");
            }

            _logger.LogInformation("Venda {VendaId} adicionada.", venda.Id);
            return Ok();
        }

        [HttpPut]
        [Authorize(Roles = "Administrador")]
        public async Task<IActionResult> Update(Venda venda)
        {
            _logger.LogInformation("Atualizando venda {VendaId}.", venda?.Id);

            if (venda == null)
                return BadRequest("Venda não pode ser nula.");
            if (IsFutureSaleDate(venda.DtInclusao))
                return BadRequest("A data da venda não pode ser futura.");

            var vendaAtual = await _db.Vendas.FindAsync(venda.Id);
            if (vendaAtual == null)
                return NotFound("Venda inexistente.");
            if (vendaAtual.DtExclusao.HasValue)
                return NotFound("Venda inexistente.");

            var vendedorAtual = await _db.Vendedores.FindAsync(vendaAtual.VendedorId);
            if (vendedorAtual == null)
                return NotFound("Vendedor relacionado à venda não encontrado.");
            if (!vendedorAtual.Situacao.Equals("Ativo", StringComparison.OrdinalIgnoreCase))
                return BadRequest("Não é possível editar uma venda de vendedor inativo.");

            var vendedor = await _db.Vendedores.FindAsync(venda.VendedorId);
            if (vendedor == null)
                return NotFound("Vendedor relacionado à venda não encontrado.");
            if (vendedor.Situacao != "Ativo")
                return BadRequest("Somente vendedores ativos podem ser vinculados à venda.");
            if (venda.Valor <= 0)
                return BadRequest("O valor da venda deve ser maior que zero.");
            if (string.IsNullOrWhiteSpace(venda.Descricao))
                return BadRequest("A descrição da venda é obrigatória.");

            vendaAtual.Valor = venda.Valor;
            vendaAtual.Descricao = venda.Descricao;
            vendaAtual.VendedorId = venda.VendedorId;
            if (venda.DtInclusao != default)
                vendaAtual.DtInclusao = HoraBrasil.ParaDataComercial(venda.DtInclusao);
            vendaAtual.DtAlteracao = DateTime.UtcNow;

            _db.Vendas.Update(vendaAtual);
            try
            {
                await _db.SaveChangesAsync();
            }
            catch (DbUpdateException ex) when (DatabaseConstraints.IsForeignKeyViolation(ex))
            {
                _logger.LogWarning(ex, "O vendedor {VendedorId} foi removido durante a atualização da venda.", venda.VendedorId);
                return Conflict("O vendedor não está mais disponível para esta venda.");
            }

            _logger.LogInformation("Venda {VendaId} atualizada.", venda.Id);
            return Ok();
        }


        [HttpDelete]
        [Authorize(Roles = "Administrador")]
        [Route("{id}")]
        public async Task<IActionResult> Delete(long id)
        {
            _logger.LogInformation("Inativando venda {VendaId}.", id);

            var venda = await _db.Vendas.FindAsync(id);

            if (venda == null)
                return NotFound("Venda inexistente.");
            if (venda.DtExclusao.HasValue)
                return NotFound("Venda inexistente.");

            venda.DtExclusao = DateTime.UtcNow;

            _db.Vendas.Update(venda);
            await _db.SaveChangesAsync();

            _logger.LogInformation("Venda {VendaId} inativada.", id);
            return Ok();
        }

        private static bool IsFutureSaleDate(DateTime date)
        {
            var data = HoraBrasil.ParaDataComercial(date);
            return data.Date > HoraBrasil.Hoje;
        }

    }
}
