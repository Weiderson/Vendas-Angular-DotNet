using System.Text.Json;

namespace Vendas.Metas;

public sealed record ParticipanteMeta(long Id, string Nome, bool Externo);

public sealed record MetaVendedor(ParticipanteMeta Vendedor, long Centavos);

public sealed record RateioMeta(decimal PercentualExterno, IReadOnlyList<MetaVendedor> Vendedores)
{
    public static RateioMeta? Ler(string? json) =>
        json is null ? null : JsonSerializer.Deserialize<RateioMeta>(json, JsonSerializerOptions.Web);

    public string Serializar() => JsonSerializer.Serialize(this, JsonSerializerOptions.Web);
}
