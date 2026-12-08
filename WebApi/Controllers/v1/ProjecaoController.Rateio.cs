using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Vendas.Metas;
using WebApi.Domain.Model;
using WebApi.Infrastructure;

namespace WebApi.Controllers.v1;

public partial class ProjecaoController
{
    [HttpPost("ano/{ano:int}/rateio/previa")]
    public Task<IActionResult> PreverRateio(int ano, [FromBody] RateioRequest request, CancellationToken cancellationToken) =>
        ProcessarRateio(ano, request, salvar: false, cancellationToken);

    [HttpPut("ano/{ano:int}/rateio")]
    [Authorize(Roles = "Administrador")]
    public Task<IActionResult> SalvarRateio(int ano, [FromBody] RateioRequest request, CancellationToken cancellationToken) =>
        ProcessarRateio(ano, request, salvar: true, cancellationToken);

    private async Task<IActionResult> ProcessarRateio(int ano, RateioRequest request, bool salvar, CancellationToken cancellationToken)
    {
        if (ano is < 1000 or > 9998 || request.Valor is <= 0 or > int.MaxValue ||
            request.PercentualExterno is < 0 or > 1000 || decimal.Round(request.PercentualExterno, 2) != request.PercentualExterno)
            return BadRequest(new { message = "Informe ano válido, meta inteira positiva e acréscimo entre 0 e 1.000%, com até duas casas decimais." });

        var anoTexto = ano.ToString(CultureInfo.InvariantCulture);
        var projecao = await _db.Projecoes.SingleOrDefaultAsync(p => p.Ano == anoTexto, cancellationToken);
        if (projecao?.DtExclusao != null || salvar && request.Editar != (projecao != null))
            return Conflict(new { message = "A situação da meta mudou. Recarregue a página antes de salvar." });

        var versaoAtual = (projecao?.DtAlteracao?.Ticks ?? 0).ToString(CultureInfo.InvariantCulture);
        if (request.Editar && request.Versao is not null && (projecao is null || request.Versao != versaoAtual))
            return Conflict(new { message = "A meta foi alterada em outra sessão. Recarregue a página antes de salvar." });

        var anterior = RateioMeta.Ler(projecao?.RateioJson);
        IReadOnlyCollection<ParticipanteMeta> participantes;
        if (anterior != null)
        {
            // Ao editar a meta, usamos a equipe que já foi registrada para aquele ano.
            participantes = anterior.Vendedores.Select(meta => meta.Vendedor).ToArray();
        }
        else
        {
            var inicio = new DateTime(ano, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            var fim = inicio.AddYears(1);
            var anoEncerrado = DateTime.UtcNow >= fim;
            participantes = await _db.Vendedores.AsNoTracking()
                .Where(v => v.DtInclusao < fim && (anoEncerrado
                    ? v.DtExclusao == null || v.DtExclusao >= inicio
                    : v.Situacao == "Ativo"))
                .Select(v => new ParticipanteMeta(v.Id!.Value, v.NomeCompleto, v.Relacionamento == "Externo"))
                .ToListAsync(cancellationToken);
        }

        if (participantes.Count == 0)
            return UnprocessableEntity(new { message = "Nenhum vendedor elegível para ratear a meta deste ano." });

        var rateio = CalculoRateioMeta.Calcular(request.Valor, request.PercentualExterno, participantes);
        if (!salvar)
            return Ok(rateio);

        if (projecao == null)
        {
            projecao = new Projecao { Ano = anoTexto };
            _db.Projecoes.Add(projecao);
        }

        projecao.Valor = request.Valor;
        projecao.RateioJson = rateio.Serializar();
        projecao.DtAlteracao = DateTime.UtcNow;
        return await GravarAsync(cancellationToken) ?? Ok(rateio);
    }

    private static void AtualizarValor(Projecao projecao, long valor)
    {
        var rateio = RateioMeta.Ler(projecao.RateioJson);
        if (rateio != null)
            projecao.RateioJson = CalculoRateioMeta.Calcular(valor, rateio.PercentualExterno,
                rateio.Vendedores.Select(meta => meta.Vendedor).ToArray()).Serializar();

        projecao.Valor = valor;
        projecao.DtAlteracao = DateTime.UtcNow;
    }

    private async Task<IActionResult?> GravarAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
            return null;
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict(new { message = "A meta foi alterada em outra sessão. Recarregue a página antes de salvar." });
        }
        catch (DbUpdateException ex) when (DatabaseConstraints.IsUniqueViolation(ex))
        {
            return Conflict(new { message = "Já existe uma projeção para este ano." });
        }
    }

    public sealed record RateioRequest(long Valor, decimal PercentualExterno, bool Editar, string? Versao = null);
}
