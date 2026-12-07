using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Newtonsoft.Json;
using WebApp.Models;
using WebApp.ViewModels;

namespace WebApp.Services;

public sealed class VendedorApiService(WebApiClientFactory clientFactory)
{
    public async Task<IReadOnlyList<VendedorVM>> ObterAsync(CancellationToken cancellationToken)
    {
        using var client = await clientFactory.CreateAsync();
        using var response = await client.GetAsync("api/v1/vendedor?incluirInativos=true", cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        return JsonConvert.DeserializeObject<List<VendedorVM>>(json)
            ?? throw new InvalidDataException("A API retornou uma lista de vendedores inválida.");
    }

    public async Task<VendedorVM?> ObterPorIdAsync(long id, CancellationToken cancellationToken)
    {
        using var client = await clientFactory.CreateAsync();
        using var response = await client.GetAsync($"api/v1/vendedor/{id}", cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;

        await EnsureSuccessAsync(response, cancellationToken);
        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        var vendedor = JsonConvert.DeserializeObject<VendedorVM>(json);
        if (vendedor == null || vendedor.Id != id)
            throw new InvalidDataException("A API retornou um vendedor inválido.");
        return vendedor;
    }

    public async Task SalvarAsync(VendedorApiInput vendedor, bool editar, CancellationToken cancellationToken)
    {
        using var client = await clientFactory.CreateAsync();
        var dados = new
        {
            vendedor.Id,
            vendedor.NomeCompleto,
            vendedor.DocumentoTipo,
            vendedor.DocumentoNumero,
            vendedor.Telefone,
            vendedor.Relacionamento,
            vendedor.Email,
            Situacao = "Ativo"
        };
        using var response = editar
            ? await client.PutAsJsonAsync("api/v1/vendedor?preservarSituacao=true", dados, cancellationToken)
            : await client.PostAsJsonAsync("api/v1/vendedor", dados, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
    }

    public async Task ExcluirAsync(long id, CancellationToken cancellationToken)
    {
        using var client = await clientFactory.CreateAsync();
        using var response = await client.DeleteAsync($"api/v2/vendedor/{id}", cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
    }

    public async Task<Foto?> ObterFotoAsync(long vendedorId, CancellationToken cancellationToken)
    {
        using var client = await clientFactory.CreateAsync();
        using var response = await client.GetAsync($"api/v3/foto/{vendedorId}", cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;

        await EnsureSuccessAsync(response, cancellationToken);
        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        var foto = JsonConvert.DeserializeObject<Foto>(json);
        if (foto == null || foto.Id <= 0 || foto.VendedorId != vendedorId
            || foto.ConteudoArquivo is not { Length: > 0 } || foto.TipoArquivo is not ("image/png" or "image/jpeg"))
            throw new InvalidDataException("A API retornou uma foto inválida.");
        return foto;
    }

    public async Task SalvarFotoAsync(long vendedorId, long? fotoId, IFormFile file, CancellationToken cancellationToken)
    {
        using var client = await clientFactory.CreateAsync();
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(vendedorId.ToString(System.Globalization.CultureInfo.InvariantCulture)), "VendedorId");
        var content = new StreamContent(file.OpenReadStream());
        content.Headers.ContentType = new MediaTypeHeaderValue(file.ContentType);
        form.Add(content, "File", Path.GetFileName(file.FileName));
        using var response = fotoId.HasValue
            ? await client.PutAsync($"api/v3/foto/{fotoId.Value}", form, cancellationToken)
            : await client.PostAsync("api/v3/foto/Upload", form, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
    }

    public async Task ExcluirFotoAsync(long fotoId, CancellationToken cancellationToken)
    {
        using var client = await clientFactory.CreateAsync();
        using var response = await client.DeleteAsync($"api/v3/foto/{fotoId}", cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
            return;

        var message = response.StatusCode == HttpStatusCode.Conflict ||
            ((response.StatusCode == HttpStatusCode.BadRequest || response.StatusCode == HttpStatusCode.RequestEntityTooLarge) &&
             response.Content.Headers.ContentType?.MediaType == "text/plain")
            ? await response.Content.ReadAsStringAsync(cancellationToken)
            : "A API não conseguiu concluir a operação.";
        throw new HttpRequestException(message, null, response.StatusCode);
    }
}
