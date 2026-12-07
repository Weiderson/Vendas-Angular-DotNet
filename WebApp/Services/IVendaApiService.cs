using WebApp.ViewModels;

using WebApp.Model;

namespace WebApp.Services;

public interface IVendaApiService
{
    Task<IReadOnlyList<VendaVM>> ObterVendasAsync(
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<VendedorVendaOptionVM>> ObterVendedoresAtivosAsync(
        CancellationToken cancellationToken = default);
    Task CriarVendaAsync(Venda venda, CancellationToken cancellationToken = default);
    Task AtualizarVendaAsync(Venda venda, CancellationToken cancellationToken = default);
    Task ExcluirVendaAsync(long id, CancellationToken cancellationToken = default);
}
