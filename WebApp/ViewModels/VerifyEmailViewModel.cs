using System.ComponentModel.DataAnnotations;

namespace WebApp.ViewModels
{
    public class VerifyEmailViewModel
    {
        [Required(ErrorMessage = "Informe seu e-mail.")]
        [EmailAddress(ErrorMessage = "Informe um endereço de e-mail válido.")]
        public string Email { get; set; } = string.Empty;
    }
}