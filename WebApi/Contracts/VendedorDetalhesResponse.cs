namespace WebApi.Contracts;

/// <summary>Dados cadastrais e datas de um vendedor.</summary>
public sealed record VendedorDetalhesResponse(
    long? Id,
    string NomeCompleto,
    string DocumentoTipo,
    string DocumentoNumero,
    string Telefone,
    string Relacionamento,
    string Situacao,
    string Email,
    DateOnly DtInclusao,
    DateOnly? DtExclusao);
