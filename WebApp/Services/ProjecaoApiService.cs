using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using Vendas.Metas;

namespace WebApp.Services;

public sealed class ProjecaoApiService(WebApiClientFactory clientFactory)
{
    public async Task<IReadOnlyList<MetaApiItem>> ListarAsync(CancellationToken cancellationToken)
    {
        using var client = await clientFactory.CreateAsync();
        using var response = await client.GetAsync("api/v1/projecao", cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            var message = response.Content.Headers.ContentType?.MediaType == "application/json"
                ? await response.Content.ReadFromJsonAsync<string>(cancellationToken: cancellationToken)
                : await response.Content.ReadAsStringAsync(cancellationToken);
            if (message?.Trim() == "Lista de projeções vazia.")
                return [];
        }

        EnsureSuccess(response);
        var projecoes = await response.Content.ReadFromJsonAsync<List<ProjecaoResponse?>>(cancellationToken: cancellationToken)
            ?? throw new InvalidDataException("A API retornou uma lista de projeções inválida.");
        var metas = new List<MetaApiItem>();
        foreach (var projecao in projecoes)
        {
            if (projecao == null)
                throw new InvalidDataException("A API retornou uma projeção inválida.");
            if (projecao.DtExclusao != null)
                continue;
            if (projecao.Id is not long id || id <= 0 ||
                !int.TryParse(projecao.Ano, NumberStyles.None, CultureInfo.InvariantCulture, out var ano) ||
                ano is < 1 or > 9998 || projecao.Valor is not long valor || valor is < int.MinValue or > int.MaxValue)
                throw new InvalidDataException("A API retornou uma projeção inválida.");
            var versao = (projecao.DtAlteracao?.Ticks ?? 0).ToString(CultureInfo.InvariantCulture);
            metas.Add(new MetaApiItem(ano, valor, projecao.PercentualExterno, versao));
        }
        return metas.OrderByDescending(meta => meta.Ano).ToList();
    }

    public async Task CriarMetaAsync(int ano, long valor, CancellationToken cancellationToken)
    {
        using var client = await clientFactory.CreateAsync();
        using var response = await client.PostAsJsonAsync(
            "api/v1/projecao", new { ano = ano.ToString(CultureInfo.InvariantCulture), valor }, cancellationToken);
        if (response.StatusCode == HttpStatusCode.BadRequest)
            throw new HttpRequestException("Já existe uma projeção para este ano ou os dados são inválidos.", null, response.StatusCode);
        EnsureSuccess(response);
    }

    public async Task SalvarMetaAsync(int ano, long valor, CancellationToken cancellationToken)
    {
        using var client = await clientFactory.CreateAsync();
        using var response = await client.PutAsJsonAsync(YearPath(ano), new { valor }, cancellationToken);
        EnsureSuccess(response);
    }

    public async Task<(RateioMeta? Rateio, HttpStatusCode Status, string? Mensagem)> DistribuirAsync(
        int ano, RateioMetaInput input, bool salvar, CancellationToken cancellationToken)
    {
        using var client = await clientFactory.CreateAsync();
        var path = YearPath(ano) + "/rateio";
        using var response = salvar
            ? await client.PutAsJsonAsync(path, input, cancellationToken)
            : await client.PostAsJsonAsync(path + "/previa", input, cancellationToken);
        if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Conflict or HttpStatusCode.UnprocessableEntity)
        {
            var erro = await response.Content.ReadFromJsonAsync<ErroRateio>(cancellationToken: cancellationToken);
            return (null, response.StatusCode, erro?.Message);
        }
        EnsureSuccess(response);
        var rateio = await response.Content.ReadFromJsonAsync<RateioMeta>(cancellationToken: cancellationToken)
            ?? throw new InvalidDataException("A API retornou um rateio inválido.");
        return (rateio, response.StatusCode, null);
    }

    private static string YearPath(int ano) =>
        $"api/v1/projecao/ano/{ano.ToString(CultureInfo.InvariantCulture)}";

    private static void EnsureSuccess(HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException("A API de projeções não conseguiu concluir a operação.", null, response.StatusCode);
    }

    private sealed class ProjecaoResponse
    {
        public long? Id { get; set; }
        public string? Ano { get; set; }
        public long? Valor { get; set; }
        public DateTime? DtAlteracao { get; set; }
        public DateTime? DtExclusao { get; set; }
        public decimal? PercentualExterno { get; set; }
    }

    private sealed record ErroRateio(string? Message);
}

public sealed record MetaApiItem(int Ano, long Valor, decimal? PercentualExterno, string Versao);
public sealed record RateioMetaInput(long Valor, decimal PercentualExterno, bool Editar, string? Versao = null);
