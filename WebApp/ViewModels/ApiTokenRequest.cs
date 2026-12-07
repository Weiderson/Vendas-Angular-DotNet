using System.ComponentModel.DataAnnotations;

namespace WebApp.ViewModels;

public sealed class ApiTokenRequest
{
    [Required]
    [EmailAddress]
    public string Email { get; set; } = string.Empty;

    [Required]
    public string Password { get; set; } = string.Empty;
}
