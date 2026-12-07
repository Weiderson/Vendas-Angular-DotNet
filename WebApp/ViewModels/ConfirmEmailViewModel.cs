using System.ComponentModel.DataAnnotations;

namespace WebApp.ViewModels;

public sealed class ConfirmEmailViewModel
{
    [Required]
    public string UserId { get; set; } = string.Empty;

    [Required]
    public string Code { get; set; } = string.Empty;
}
