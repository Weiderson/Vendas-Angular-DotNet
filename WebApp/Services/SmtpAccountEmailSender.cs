using System.Net;
using System.Net.Mail;
using System.Text;

namespace WebApp.Services;

public sealed class SmtpAccountEmailSender : IAccountEmailSender
{
    private const string SystemName = "PROJEÇÃO/API VENDA";

    private readonly IConfiguration _configuration;
    private readonly IWebHostEnvironment _environment;
    private readonly ILogger<SmtpAccountEmailSender> _logger;

    public SmtpAccountEmailSender(
        IConfiguration configuration,
        IWebHostEnvironment environment,
        ILogger<SmtpAccountEmailSender> logger)
    {
        _configuration = configuration;
        _environment = environment;
        _logger = logger;
    }

    public async Task SendPasswordResetAsync(
        string email,
        string resetLink,
        CancellationToken cancellationToken)
    {
        var body =
            $"Olá,{Environment.NewLine}{Environment.NewLine}" +
            $"Recebemos uma solicitação para redefinir a senha da sua conta no {SystemName}.{Environment.NewLine}{Environment.NewLine}" +
            $"Para cadastrar uma nova senha, acesse o link abaixo:{Environment.NewLine}{resetLink}{Environment.NewLine}{Environment.NewLine}" +
            $"Se você não solicitou essa alteração, ignore este e-mail. A senha só será alterada após concluir o processo pelo link.{Environment.NewLine}{Environment.NewLine}" +
            $"Atenciosamente,{Environment.NewLine}Equipe {SystemName}";

        await SendEmailAsync(
            email,
            "Redefinição de senha",
            body,
            "Password reset",
            resetLink,
            cancellationToken);
    }

    public async Task SendEmailConfirmationAsync(
        string email,
        string confirmationLink,
        CancellationToken cancellationToken)
    {
        var body =
            $"Olá,{Environment.NewLine}{Environment.NewLine}" +
            $"Para confirmar o endereço de e-mail da sua conta no {SystemName}, acesse o link abaixo:{Environment.NewLine}{confirmationLink}{Environment.NewLine}{Environment.NewLine}" +
            $"Se você não solicitou este cadastro, ignore esta mensagem.{Environment.NewLine}{Environment.NewLine}" +
            $"Atenciosamente,{Environment.NewLine}Equipe {SystemName}";

        await SendEmailAsync(
            email,
            "Confirmação de e-mail",
            body,
            "Email confirmation",
            confirmationLink,
            cancellationToken);
    }

    private async Task SendEmailAsync(
        string email,
        string subject,
        string body,
        string emailPurpose,
        string link,
        CancellationToken cancellationToken)
    {
        var smtp = _configuration.GetSection("Smtp");
        var host = smtp["Host"];
        var fromAddress = smtp["FromAddress"];
        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(fromAddress))
        {
            if (_environment.IsDevelopment())
            {
                _logger.LogInformation(
                    "{EmailPurpose} link for {Email}: {Link}",
                    emailPurpose,
                    email,
                    link);
                return;
            }

            throw new InvalidOperationException("SMTP Host and FromAddress must be configured.");
        }

        var userName = smtp["UserName"];
        var password = smtp["Password"];
        if (string.IsNullOrWhiteSpace(userName) != string.IsNullOrWhiteSpace(password))
        {
            throw new InvalidOperationException("SMTP UserName and Password must be configured together.");
        }

        var port = smtp.GetValue<int?>("Port") ?? 587;
        var enableSsl = smtp.GetValue<bool?>("EnableSsl") ?? true;
        using var message = new MailMessage(fromAddress, email)
        {
            Subject = $"{SystemName} - {subject}",
            SubjectEncoding = Encoding.UTF8,
            Body = body,
            BodyEncoding = Encoding.UTF8,
            IsBodyHtml = false
        };
        using var client = new SmtpClient(host, port)
        {
            EnableSsl = enableSsl
        };

        if (!string.IsNullOrWhiteSpace(userName))
        {
            client.Credentials = new NetworkCredential(userName, password);
        }

        await client.SendMailAsync(message, cancellationToken);
    }
}
