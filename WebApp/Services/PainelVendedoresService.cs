using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Vendas.Metas;
using WebApp.Domain.Model;
using WebApp.ViewModels;

namespace WebApp.Services;

public sealed class PainelVendedoresService : IPainelVendedoresService
{
    private readonly Data.AppContext _db;

    public PainelVendedoresService(Data.AppContext db)
    {
        _db = db;
    }

    public async Task<PainelVendedoresResult> ObterAsync(
        bool incluirInativos,
        int? anoSolicitado = null,
        CancellationToken cancellationToken = default)
    {
        if (anoSolicitado is < 1000 or > 9998)
            throw new ArgumentOutOfRangeException(nameof(anoSolicitado), "Informe um ano entre 1000 e 9998.");

        var anosComVendas = await _db.Vendas
            .AsNoTracking()
            .Where(venda =>
                venda.DtExclusao == null &&
                venda.DtInclusao.Year >= 1000 &&
                venda.DtInclusao.Year <= 9998)
            .Select(venda => venda.DtInclusao.Year)
            .Distinct()
            .OrderByDescending(vendaAno => vendaAno)
            .ToListAsync(cancellationToken);

        var anoAtual = HoraBrasil.Hoje.Year;
        var anoSelecionado = anoSolicitado.HasValue
            ? anoSolicitado.Value
            : (anosComVendas.Contains(anoAtual)
                ? anoAtual
                : anosComVendas.FirstOrDefault());

        if (anoSelecionado == 0)
        {
            anoSelecionado = anoAtual;
        }

        var anoTexto = anoSelecionado.ToString(CultureInfo.InvariantCulture);
        var inicioAno = new DateTime(anoSelecionado, 1, 1);
        var inicioProximoAno = inicioAno.AddYears(1);
        var metaAnual = await _db.Projecoes
            .AsNoTracking()
            .Where(p => p.Ano == anoTexto && p.DtExclusao == null)
            .Select(p => new { p.Valor, p.RateioJson })
            .FirstOrDefaultAsync(cancellationToken);
        var projecao = metaAnual?.Valor ?? 0;
        var rateio = RateioMeta.Ler(metaAnual?.RateioJson);

        var vendedores = await (
            from vendedor in _db.Vendedores.AsNoTracking()
            join venda in _db.Vendas.AsNoTracking() on vendedor.Id equals venda.VendedorId
            into vendasAgrupadas
            let total = vendasAgrupadas
                .Where(venda =>
                    venda.DtExclusao == null &&
                    venda.DtInclusao >= inicioAno &&
                    venda.DtInclusao < inicioProximoAno)
                .Sum(venda => venda.Valor)
            let primeiraVenda = vendasAgrupadas
                .Where(venda => venda.DtExclusao == null)
                .OrderBy(venda => venda.DtInclusao)
                .Select(venda => venda.DtInclusao)
                .FirstOrDefault()
            select new VendedorVM
            {
                Id = vendedor.Id,
                NomeCompleto = vendedor.NomeCompleto,
                Email = vendedor.Email,
                Telefone = vendedor.Telefone,
                Relacionamento = vendedor.Relacionamento,
                DtInclusao = vendedor.DtInclusao,
                DtExclusao = vendedor.DtExclusao,
                DataPrimeiraVenda = primeiraVenda,
                Situacao = vendedor.Situacao,
                ValorTotal = total
            }).ToListAsync(cancellationToken);

        var cultura = CultureInfo.GetCultureInfo("pt-BR");

        foreach (var vendedor in vendedores)
        {
            vendedor.ValorTotalCurrency = vendedor.ValorTotal.ToString("C0", cultura);

            if (vendedor.Situacao.Equals("Ativo", StringComparison.OrdinalIgnoreCase))
            {
                vendedor.Situacao = "Ativo";
            }
            else if (vendedor.Situacao.Equals("Inativo", StringComparison.OrdinalIgnoreCase))
            {
                vendedor.Situacao = "Inativo";
            }
            else
            {
                throw new InvalidDataException($"Situação inválida para o vendedor {vendedor.Id}.");
            }
        }

        var quantidadeVendedoresAtivos = vendedores.Count(v => v.Situacao == "Ativo");
        var quantidadeVendedoresPlanejada = vendedores.Count(vendedor =>
            vendedor.DtInclusao.HasValue &&
            vendedor.DtInclusao.Value.Year <= anoSelecionado &&
            (vendedor.DtExclusao == null ||
             vendedor.DtExclusao.Value >= inicioAno));

        if (quantidadeVendedoresPlanejada == 0)
        {
            quantidadeVendedoresPlanejada = vendedores.Count;
        }

        var metaIndividualOriginal = quantidadeVendedoresPlanejada > 0
            ? Convert.ToInt64(projecao) / quantidadeVendedoresPlanejada
            : 0;

        var vendasInativosAno = vendedores
            .Where(vendedor => vendedor.Situacao.Equals("Inativo", StringComparison.OrdinalIgnoreCase))
            .Sum(vendedor => vendedor.ValorTotal);

        var saldoMetaAtivos = Math.Max(Convert.ToDecimal(projecao) - vendasInativosAno, 0m);
        var metaIndividualAjustada = quantidadeVendedoresAtivos > 0
            ? Convert.ToInt64(Math.Floor(saldoMetaAtivos / quantidadeVendedoresAtivos))
            : 0;

        var metasPorVendedor = rateio?.Vendedores.ToDictionary(meta => meta.Vendedor.Id);
        var vendasPorVendedor = vendedores.Where(vendedor => vendedor.Id.HasValue)
            .ToDictionary(vendedor => vendedor.Id!.Value);
        var metasPorGrupo = rateio?.Vendedores.GroupBy(meta => meta.Vendedor.Externo).OrderBy(grupo => grupo.Key)
            .Select(grupo => new MetaGrupoPainel(grupo.Key ? "Externos" : "Internos",
                grupo.Sum(meta => meta.Centavos) / 100m,
                grupo.Sum(meta => vendasPorVendedor.GetValueOrDefault(meta.Vendedor.Id)?.ValorTotal ?? 0m)))
            .ToArray();

        foreach (var vendedor in vendedores)
        {
            // Metas antigas são recalculadas. O rateio salvo guarda o valor de cada vendedor.
            vendedor.MetaIndividual = metasPorVendedor != null
                ? (metasPorVendedor.GetValueOrDefault(vendedor.Id.GetValueOrDefault())?.Centavos ?? 0) / 100m
                : vendedor.Situacao.Equals("Ativo", StringComparison.OrdinalIgnoreCase)
                ? Convert.ToDecimal(metaIndividualAjustada)
                : Convert.ToDecimal(metaIndividualOriginal);
            vendedor.MetaIndividualCurrency = vendedor.MetaIndividual.ToString(rateio is null ? "C0" : "C2", cultura);
            vendedor.Perc = vendedor.MetaIndividual > 0
                ? (vendedor.ValorTotal / vendedor.MetaIndividual).ToString("0.00%", cultura)
                : "0.00%";
        }

        var vendedoresAtivos = vendedores
            .Where(vendedor => vendedor.Situacao.Equals("Ativo", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(vendedor => vendedor.ValorTotal)
            .ThenByDescending(vendedor => vendedor.NomeCompleto)
            .ToList();

        var vendedoresParaGrid = incluirInativos
            ? vendedores
                .OrderByDescending(vendedor => vendedor.ValorTotal)
                .ThenByDescending(vendedor => vendedor.NomeCompleto)
                .ToList()
            : vendedoresAtivos;

        return new PainelVendedoresResult
        {
            Vendedores = vendedoresParaGrid,
            TotalVendasAtivas = vendedoresAtivos.Sum(vendedor => vendedor.ValorTotal),
            Projecao = projecao,
            QuantidadeVendedoresAtivos = quantidadeVendedoresAtivos,
            ProjecaoIndividual = metaIndividualAjustada,
            ProjecaoIndividualOriginal = metaIndividualOriginal,
            QuantidadeVendedoresPlanejada = quantidadeVendedoresPlanejada,
            MetasPorGrupo = metasPorGrupo,
            VendasInativosAno = vendasInativosAno,
            AnoSelecionado = anoSelecionado,
            AnosComVendas = anosComVendas
        };
    }
}
