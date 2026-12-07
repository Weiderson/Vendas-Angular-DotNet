namespace Vendas.Metas;

public static class CalculoRateioMeta
{
    public static RateioMeta Calcular(long valor, decimal percentual, IReadOnlyCollection<ParticipanteMeta> vendedores)
    {
        var totalCentavos = valor * 100;
        var pesoExterno = 1m + percentual / 100m;
        var pesoTotal = vendedores.Sum(vendedor => vendedor.Externo ? pesoExterno : 1m);
        var parcelas = vendedores.Select(vendedor =>
        {
            var cota = totalCentavos * (vendedor.Externo ? pesoExterno : 1m) / pesoTotal;
            var centavos = (long)decimal.Floor(cota);
            return (Vendedor: vendedor, Centavos: centavos, Fracao: cota - centavos);
        }).OrderByDescending(parcela => parcela.Fracao).ThenBy(parcela => parcela.Vendedor.Id).ToArray();

        // Os centavos que sobram vão para as maiores frações. Em caso de empate, vale o menor ID.
        var centavosRestantes = totalCentavos - parcelas.Sum(parcela => parcela.Centavos);
        return new RateioMeta(percentual, parcelas
            .Select((parcela, indice) => new MetaVendedor(parcela.Vendedor, parcela.Centavos + (indice < centavosRestantes ? 1 : 0)))
            .OrderBy(meta => meta.Vendedor.Nome, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(meta => meta.Vendedor.Id)
            .ToArray());
    }
}
