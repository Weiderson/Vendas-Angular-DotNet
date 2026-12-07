using System.ComponentModel.DataAnnotations;

namespace WebApp.ViewModels;

public sealed class VendedorApiInput
{
    public long? Id { get; set; }

    [Required, StringLength(200)]
    public string NomeCompleto { get; set; } = string.Empty;

    [Required, StringLength(100)]
    public string DocumentoTipo { get; set; } = string.Empty;

    [Required, StringLength(100)]
    public string DocumentoNumero { get; set; } = string.Empty;

    [Required, StringLength(50)]
    public string Telefone { get; set; } = string.Empty;

    [Required, RegularExpression("Contratado|Externo", ErrorMessage = "Selecione Contratado ou Externo.")]
    public string Relacionamento { get; set; } = string.Empty;

    [Required, EmailAddress, StringLength(100)]
    public string Email { get; set; } = string.Empty;
}
