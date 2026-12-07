using WebApp.ViewModels;

namespace WebApp.Services;

public interface IPainelVendedoresService
{
    Task<PainelVendedoresResult> ObterAsync(
        bool incluirInativos,
        int? ano = null,
        CancellationToken cancellationToken = default);
}
