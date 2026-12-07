using WebApi.Infrastructure;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebApi.Application.ViewModel;
using WebApi.Domain.Model;
using WebApi.infrastructure;
using SkiaSharp;

namespace WebApi.Controllers.v3
{
    [Authorize]
    [ApiController]
    [Route("api/v{version:apiVersion}/foto")]
    [ApiVersion("3.0")]
    public class FotoController : ControllerBase
    {
        private readonly Context _db;
        private readonly ILogger<FotoController> _logger;

        public FotoController(Context db, ILogger<FotoController> logger)
        {
            _db = db;
            _logger = logger;
        }

        [HttpGet]
        [ProducesResponseType(typeof(IEnumerable<Foto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> Get(
            [FromQuery] int? pagina = null,
            [FromQuery] int? tamanhoPagina = null)
        {
            _logger.LogInformation("Buscando fotos.");
            var consulta = _db.Fotos.AsNoTracking();
            if (!Paginacao.TentarAplicar(consulta, pagina, tamanhoPagina, item => item.Id, out consulta))
                return BadRequest(Paginacao.MensagemLimite);

            var fotos = await consulta
                .Select(foto => new
                {
                    foto.Id,
                    foto.VendedorId,
                    foto.NomeArquivo,
                    foto.TipoArquivo,
                    foto.DtInclusao,
                    foto.DtExclusao
                })
                .ToListAsync();

            _logger.LogInformation("Retornando {QuantidadeFotos} fotos.", fotos.Count);
            return Ok(fotos);
        }


        [HttpGet("{id}")]
        [HttpGet("vendedor/{id}")]
        [ProducesResponseType(typeof(Foto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> Get(long id)
        {
            _logger.LogInformation("Buscando foto do vendedor {VendedorId}.", id);

            var foto = await _db.Fotos.FirstOrDefaultAsync(f => f.VendedorId == id);

            if (foto == null)
                return NotFound("Foto inexistente.");

            _logger.LogInformation("Foto do vendedor {VendedorId} retornada.", id);
            return Ok(foto);
        }

        [HttpGet("arquivo/{fotoId}")]
        [ProducesResponseType(typeof(Foto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> GetPorFoto(long fotoId)
        {
            var foto = await _db.Fotos.AsNoTracking()
                .FirstOrDefaultAsync(f => f.Id == fotoId);
            if (foto == null)
                return NotFound(new { message = "Foto inexistente." });
            return Ok(foto);
        }


        [HttpDelete]
        [Authorize(Roles = "Administrador")]
        [Route("{id}")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> Delete(long id)
        {
            _logger.LogInformation("Excluindo foto {FotoId}.", id);

            var foto = await _db.Fotos.FindAsync(id);

            if (foto == null)
                return NotFound("Foto inexistente.");

            _db.Fotos.Remove(foto);
            await _db.SaveChangesAsync();

            _logger.LogInformation("Foto {FotoId} excluída.", id);
            return Ok();
        }


        [HttpPost]
        [Authorize(Roles = "Administrador")]
        [Route("Upload")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status409Conflict)]
        [ProducesResponseType(StatusCodes.Status413PayloadTooLarge)]
        [RequestSizeLimit(5_500_000)]
        [RequestFormLimits(MultipartBodyLengthLimit = 5_500_000)]
        public async Task<IActionResult> Upload([FromForm] FotoVM foto)
        {
            if (foto.VendedorId <= 0)
                return BadRequest("VendedorId inválido.");

            if (foto.File is not { Length: > 0 } file)
                return BadRequest("É necessário enviar um arquivo de imagem.");

            var imagemSanitizada = await SanitizarImagemAsync(file);
            if (imagemSanitizada.Erro != null)
                return imagemSanitizada.Erro;

            var vendedor = await _db.Vendedores.FindAsync(foto.VendedorId);
            if (vendedor == null || !vendedor.Situacao.Equals("Ativo", StringComparison.OrdinalIgnoreCase))
                return NotFound("Vendedor inexistente.");

            var existingPhoto = await _db.Fotos.FirstOrDefaultAsync(
                existing => existing.VendedorId == foto.VendedorId);
            if (existingPhoto != null)
                return Conflict("Já existe uma foto na base de dados para o vendedor informado.");

            var newPhoto = new Foto
            {
                VendedorId = foto.VendedorId,
                ConteudoArquivo = imagemSanitizada.Conteudo!,
                NomeArquivo = Path.GetFileName(file.FileName),
                TipoArquivo = file.ContentType.ToLowerInvariant()
            };

            _db.Fotos.Add(newPhoto);
            try
            {
                await _db.SaveChangesAsync(HttpContext.RequestAborted);
            }
            catch (DbUpdateException ex) when (DatabaseConstraints.IsForeignKeyViolation(ex) || DatabaseConstraints.IsUniqueViolation(ex))
            {
                _logger.LogWarning(ex, "A foto ou o vendedor {VendedorId} mudou durante o envio.", foto.VendedorId);
                return Conflict("O vendedor não está mais disponível ou já possui uma foto.");
            }

            _logger.LogInformation("Foto enviada para o vendedor {VendedorId}.", foto.VendedorId);
            return Ok();
        }

        [HttpPut("{id}")]
        [Authorize(Roles = "Administrador")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status413PayloadTooLarge)]
        [RequestSizeLimit(5_500_000)]
        [RequestFormLimits(MultipartBodyLengthLimit = 5_500_000)]
        public async Task<IActionResult> Replace(long id, [FromForm] FotoVM foto)
        {
            if (id <= 0 || foto.VendedorId <= 0)
                return BadRequest("Foto ou vendedor inválido.");

            if (foto.File is not { Length: > 0 } file)
                return BadRequest("É necessário enviar um arquivo de imagem.");

            var imagemSanitizada = await SanitizarImagemAsync(file);
            if (imagemSanitizada.Erro != null)
                return imagemSanitizada.Erro;

            var vendedor = await _db.Vendedores.FindAsync(foto.VendedorId);
            if (vendedor == null || !vendedor.Situacao.Equals("Ativo", StringComparison.OrdinalIgnoreCase))
                return NotFound("Vendedor inexistente.");

            var existingPhoto = await _db.Fotos.FirstOrDefaultAsync(
                existing => existing.Id == id && existing.VendedorId == foto.VendedorId,
                HttpContext.RequestAborted);
            if (existingPhoto == null)
                return NotFound("Foto inexistente para o vendedor informado.");

            existingPhoto.ConteudoArquivo = imagemSanitizada.Conteudo!;
            existingPhoto.NomeArquivo = Path.GetFileName(file.FileName);
            existingPhoto.TipoArquivo = file.ContentType.ToLowerInvariant();
            await _db.SaveChangesAsync(HttpContext.RequestAborted);

            _logger.LogInformation("Foto {FotoId} substituída para o vendedor {VendedorId}.", id, foto.VendedorId);
            return Ok();
        }

        private async Task<(IActionResult? Erro, byte[]? Conteudo)> SanitizarImagemAsync(IFormFile file)
        {
            const long maximumFileSize = 5 * 1024 * 1024;
            const int maximumWidth = 4096;
            const int maximumHeight = 4096;
            const int maximumPixels = 16_777_216;
            if (file.Length > maximumFileSize)
                return (StatusCode(StatusCodes.Status413PayloadTooLarge, "O arquivo não pode exceder 5 MiB."), null);

            if (string.IsNullOrWhiteSpace(file.ContentType))
                return (BadRequest("O tipo de conteúdo da imagem é obrigatório."), null);

            var contentType = file.ContentType.ToLowerInvariant();
            if (contentType is not ("image/png" or "image/jpeg"))
                return (BadRequest("Apenas arquivos PNG ou JPEG são permitidos."), null);
            await using var stream = file.OpenReadStream();
            try
            {
                using var codec = SKCodec.Create(stream);
                if (codec is null || codec.Info.Width <= 0 || codec.Info.Height <= 0)
                    return (ErroImagemInvalida(), null);
                if (codec.Info.Width > maximumWidth || codec.Info.Height > maximumHeight ||
                    (long)codec.Info.Width * codec.Info.Height > maximumPixels)
                    return (BadRequest("A imagem excede o limite de 4096 x 4096 pixels ou 16 megapixels."), null);

                using var imagem = SKBitmap.Decode(codec);
                if (imagem is null)
                    return (ErroImagemInvalida(), null);

                using var limpa = new SKBitmap(
                    new SKImageInfo(imagem.Width, imagem.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
                using (var canvas = new SKCanvas(limpa))
                    canvas.DrawBitmap(imagem, 0, 0);

                using var imagemLimpa = SKImage.FromBitmap(limpa);
                var formato = contentType == "image/png"
                    ? SKEncodedImageFormat.Png
                    : SKEncodedImageFormat.Jpeg;
                using var dados = imagemLimpa.Encode(formato, 90);
                return (null, dados.ToArray());
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
            {
                return (ErroImagemInvalida(), null);
            }
        }

        private BadRequestObjectResult ErroImagemInvalida() =>
            BadRequest("O conteúdo do arquivo não corresponde a uma imagem PNG ou JPEG válida.");
    }
}

