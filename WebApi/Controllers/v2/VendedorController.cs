using WebApi.Infrastructure;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebApi.Domain.Model;
using WebApi.infrastructure;

namespace WebApi.Controllers.v2
{
    [Authorize]
    [ApiController]
    [Route("api/v{version:apiVersion}/vendedor")]
    [ApiVersion("2.0")]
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
        [ProducesResponseType(typeof(IEnumerable<Vendedor>), StatusCodes.Status200OK)]
        public async Task<IActionResult> Get()
        {
            _logger.LogInformation("Buscando vendedores ativos.");

            var vendedores = await _db.Vendedores
                .Where(v => v.Situacao == "Ativo")
                .ToListAsync();

            _logger.LogInformation("Retornando {QuantidadeVendedores} vendedores.", vendedores.Count);
            return Ok(vendedores);
        }


        [HttpGet]
        [Route("{id}")]
        [ProducesResponseType(typeof(Vendedor), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> Get(long id)
        {
            _logger.LogInformation("Buscando vendedor {VendedorId}.", id);
            var vendedor = await _db.Vendedores.FirstOrDefaultAsync(v => v.Id == id);

            if (vendedor == null)
                return NotFound("Vendedor inexistente.");

            _logger.LogInformation("Vendedor {VendedorId} retornado.", id);
            return Ok(vendedor);
        }


        [HttpDelete]
        [Authorize(Roles = "Administrador")]
        [Route("{id}")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status409Conflict)]
        public async Task<IActionResult> Delete(long id)
        {
            _logger.LogInformation("Excluindo fisicamente o vendedor {VendedorId}.", id);

            var vendedor = await _db.Vendedores.FindAsync(id);

            if (vendedor == null)
                return NotFound("Vendedor inexistente.");

            var quantidadeVendas = await _db.Vendas
                .Where(v => v.VendedorId == id)
                .CountAsync();

            if (quantidadeVendas > 0)
                return Conflict("O vendedor possui vendas e não pode ser excluído fisicamente.");

            if (await _db.Fotos.AnyAsync(foto => foto.VendedorId == id))
                return Conflict("O vendedor possui fotos e não pode ser excluído fisicamente.");

            _db.Vendedores.Entry(vendedor).State = EntityState.Deleted;
            try
            {
                await _db.SaveChangesAsync();
            }
            catch (DbUpdateException ex) when (DatabaseConstraints.IsForeignKeyViolation(ex)
                || ex.InnerException is Microsoft.Data.Sqlite.SqliteException { SqliteExtendedErrorCode: 1811 })
            {
                _logger.LogWarning(ex, "Vendedor {VendedorId} recebeu registros durante a exclusão.", id);
                return Conflict("O vendedor possui vendas ou fotos e não pode ser excluído fisicamente.");
            }

            _logger.LogInformation("Vendedor {VendedorId} excluído fisicamente.", id);
            return Ok();
        }


    }
}
