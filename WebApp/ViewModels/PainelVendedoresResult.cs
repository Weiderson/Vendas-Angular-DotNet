namespace WebApp.ViewModels;

public sealed record PainelVendedoresResult
{
    public required IReadOnlyList<VendedorVM> Vendedores { get; init; }
    public required decimal TotalVendasAtivas { get; init; }
    public required long Projecao { get; init; }
    public required int QuantidadeVendedoresAtivos { get; init; }
    public required long ProjecaoIndividual { get; init; }
    public required long ProjecaoIndividualOriginal { get; init; }
    public required int QuantidadeVendedoresPlanejada { get; init; }
    public required decimal VendasInativosAno { get; init; }
    public required int AnoSelecionado { get; init; }
    public required IReadOnlyList<int> AnosComVendas { get; init; }
    public IReadOnlyList<MetaGrupoPainel>? MetasPorGrupo { get; init; }
}

public sealed record MetaGrupoPainel(string Grupo, decimal Meta, decimal Realizado);
