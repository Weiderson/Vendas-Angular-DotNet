namespace WebApp.Services;

public interface IAccountEmailSender
{
    Task SendPasswordResetAsync(string email, string resetLink, CancellationToken cancellationToken);

    Task SendEmailConfirmationAsync(string email, string confirmationLink, CancellationToken cancellationToken);
}
