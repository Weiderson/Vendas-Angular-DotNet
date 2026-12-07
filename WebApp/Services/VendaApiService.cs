using System.Globalization;
using System.Net.Http.Json;
using System.Net;
using Newtonsoft.Json;
using WebApp.ViewModels;
using WebApp.Model;

namespace WebApp.Services;

public sealed class VendaApiService : IVendaApiService
{
    private readonly WebApiClientFactory _clientFactory;
    private readonly JsonSerializerSettings _serializerSettings;

    public VendaApiService(
        WebApiClientFactory clientFactory)
    {
        _clientFactory = clientFactory;
        _serializerSettings = new JsonSerializerSettings
        {
            NullValueHandling = NullValueHandling.Ignore,
            MissingMemberHandling = MissingMemberHandling.Ignore
        };
    }

    public async Task<IReadOnlyList<VendaVM>> ObterVendasAsync(
        CancellationToken cancellationToken = default)
    {
        using var client = await _clientFactory.CreateAsync();

        using var response = await client.GetAsync("api/v1/venda", cancellationToken);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            throw new UnauthorizedAccessException("The API rejected the access token.");
        }
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"The API returned HTTP {(int)response.StatusCode}.",
                null,
                response.StatusCode);
        }

        var result = await response.Content.ReadAsStringAsync(cancellationToken);
        var vendas = JsonConvert.DeserializeObject<List<VendaVM>>(
            result,
            _serializerSettings);

        if (vendas == null)
        {
            throw new InvalidDataException("The API returned an empty or invalid response.");
        }

        var cultura = CultureInfo.GetCultureInfo("pt-BR");
        foreach (var venda in vendas)
        {
            venda.ValorCurrency = venda.Valor.ToString("C0", cultura);
            venda.DtInclusao = HoraBrasil.Converter(venda.DtInclusao);
            venda.DtInclusaoStr = venda.DtInclusao.ToString("dd/MM/yyyy", cultura);
        }

        return vendas
            .OrderByDescending(venda => venda.Valor)
            .ThenBy(venda => venda.VendedorNome)
            .ToList();
    }

    public async Task<IReadOnlyList<VendedorVendaOptionVM>> ObterVendedoresAtivosAsync(
        CancellationToken cancellationToken = default)
    {
        var client = await _clientFactory.CreateAsync();
        using (client)
        {
            using var response = await client.GetAsync("api/v1/vendedor", cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                throw new HttpRequestException(
                    $"The API returned HTTP {(int)response.StatusCode}.",
                    null,
                    response.StatusCode);
            }

            var result = await response.Content.ReadAsStringAsync(cancellationToken);
            var vendedores = JsonConvert.DeserializeObject<List<VendedorVendaOptionVM>>(
                result,
                _serializerSettings);

            if (vendedores == null)
                throw new InvalidDataException("A API retornou uma lista de vendedores inválida.");
            return vendedores
                .Where(vendedor => vendedor.Id.HasValue)
                .OrderBy(vendedor => vendedor.NomeCompleto)
                .ToList();
        }
    }

    public async Task CriarVendaAsync(
        Venda venda,
        CancellationToken cancellationToken = default)
    {
        var client = await _clientFactory.CreateAsync();
        using (client)
        using (var response = await client.PostAsJsonAsync("api/v1/venda", venda, cancellationToken))
        {
            await EnsureMutationSuccessAsync(response, "criar", cancellationToken);
        }
    }

    public async Task AtualizarVendaAsync(
        Venda venda,
        CancellationToken cancellationToken = default)
    {
        var client = await _clientFactory.CreateAsync();
        using (client)
        using (var response = await client.PutAsJsonAsync("api/v1/venda", venda, cancellationToken))
        {
            await EnsureMutationSuccessAsync(response, "atualizar", cancellationToken);
        }
    }

    public async Task ExcluirVendaAsync(
        long id,
        CancellationToken cancellationToken = default)
    {
        var client = await _clientFactory.CreateAsync();
        using (client)
        using (var response = await client.DeleteAsync($"api/v1/venda/{id}", cancellationToken))
        {
            await EnsureMutationSuccessAsync(response, "excluir", cancellationToken);
        }
    }

    private static async Task EnsureMutationSuccessAsync(
        HttpResponseMessage response,
        string action,
        CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        var detail = await response.Content.ReadAsStringAsync(cancellationToken);
        throw new HttpRequestException(
            string.IsNullOrWhiteSpace(detail)
                ? $"Não foi possível {action} a venda."
                : detail,
            null,
            response.StatusCode);
    }
}
