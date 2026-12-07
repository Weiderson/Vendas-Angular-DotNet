using WebApp.Model;

namespace WebApp.ViewModels;

public sealed class DetalhesVendasVendedorViewModel
{
    public required VendedorVM Vendedor { get; init; }
    public required int Ano { get; init; }
    public required long ProjecaoAnual { get; init; }
    public required IReadOnlyList<Venda> Vendas { get; init; }
    public string? Foto { get; init; }
}
