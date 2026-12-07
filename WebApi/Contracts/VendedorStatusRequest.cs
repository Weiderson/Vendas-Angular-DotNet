using System.ComponentModel.DataAnnotations;

namespace WebApi.Contracts;

public sealed class VendedorStatusRequest
{
    [Required]
    public bool? Ativo { get; set; }
}
