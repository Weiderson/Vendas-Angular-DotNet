using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace WebApp.Controllers;

[AllowAnonymous]
[Route("Demonstracao")]
public sealed class DemonstracaoController : Controller
{
    private const int AnoPadrao = 2026;
    private static readonly int[] Anos = [AnoPadrao, 2025];
    private static readonly VendedorExemplo[] Equipe =
    [
        new(1, "Camila", "Interno", 50_000m, 22_800m, 19_700m),
        new(2, "Rafael", "Interno", 50_000m, 19_300m, 16_200m),
        new(3, "Júlia", "Externo", 55_000m, 26_400m, 18_200m),
    ];

    [HttpGet]
    public IActionResult Index() => View();

    [HttpGet("Dados")]
    public IActionResult Dados(int ano = AnoPadrao)
    {
        if (!ModelState.IsValid || !Anos.Contains(ano))
            return BadRequest();

        var vendedores = Equipe.Select(vendedor => new
        {
            id = vendedor.Id,
            nomeCompleto = vendedor.Nome,
            relacionamento = vendedor.Grupo,
            situacao = "Ativo",
            inativo = false,
            valorTotal = Vendas(vendedor, ano).Sum(venda => venda.Valor),
            metaIndividual = vendedor.Meta
        }).ToArray();

        return Json(new
        {
            anoSelecionado = ano,
            anosComVendas = Anos,
            projecao = vendedores.Sum(vendedor => vendedor.metaIndividual),
            totalVendasAtivas = vendedores.Sum(vendedor => vendedor.valorTotal),
            vendasInativosAno = 0m,
            quantidadeVendedoresPlanejada = vendedores.Length,
            metasPorGrupo = vendedores.GroupBy(vendedor => vendedor.relacionamento).Select(grupo => new
            {
                grupo = grupo.Key == "Externo" ? "Externos" : "Internos",
                meta = grupo.Sum(vendedor => vendedor.metaIndividual),
                realizado = grupo.Sum(vendedor => vendedor.valorTotal)
            }),
            vendedores
        });
    }

    [HttpGet("Detalhes")]
    public IActionResult Detalhes(long id, int ano = AnoPadrao)
    {
        if (!ModelState.IsValid || !Anos.Contains(ano))
            return BadRequest();
        var vendedor = Equipe.FirstOrDefault(item => item.Id == id);
        if (vendedor is null)
            return NotFound();

        var vendas = Vendas(vendedor, ano);
        return Json(new
        {
            ano,
            nomeCompleto = vendedor.Nome,
            situacao = "Ativo",
            valorTotal = vendas.Sum(venda => venda.Valor),
            metaIndividual = vendedor.Meta,
            projecaoAnual = Equipe.Sum(item => item.Meta),
            vendas
        });
    }

    private static VendaExemplo[] Vendas(VendedorExemplo vendedor, int ano)
    {
        var fator = ano == AnoPadrao ? 1m : .85m;
        return
        [
            new(vendedor.Id * 10 + 1, new DateOnly(ano, 3, 12), "Pedido de demonstração", vendedor.PrimeiraVenda * fator),
            new(vendedor.Id * 10 + 2, new DateOnly(ano, 7, 20), "Venda de demonstração", vendedor.SegundaVenda * fator)
        ];
    }

    private sealed record VendedorExemplo(long Id, string Nome, string Grupo, decimal Meta, decimal PrimeiraVenda, decimal SegundaVenda);
    private sealed record VendaExemplo(long Id, DateOnly Data, string Descricao, decimal Valor);
}
