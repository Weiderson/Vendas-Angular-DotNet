using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using System.Net.Mail;
using System.Text;
using WebApp.Models;
using WebApp.Services;
using WebApp.ViewModels;

namespace WebApp.Controllers
{
    public class AccountController : Controller
    {
        private readonly SignInManager<Users> signInManager;
        private readonly UserManager<Users> userManager;
        private readonly IAccountEmailSender accountEmailSender;
        private readonly ILogger<AccountController> logger;
        private readonly Data.UserContext userContext;

        public AccountController(
            SignInManager<Users> signInManager,
            UserManager<Users> userManager,
            IAccountEmailSender accountEmailSender,
            ILogger<AccountController> logger,
            Data.UserContext userContext)
        {
            this.signInManager = signInManager;
            this.userManager = userManager;
            this.accountEmailSender = accountEmailSender;
            this.logger = logger;
            this.userContext = userContext;
        }

        [HttpGet]
        public IActionResult Login(string? returnUrl)
        {
            return View(new LoginViewModel
            {
                ReturnUrl = Url.IsLocalUrl(returnUrl) ? returnUrl : null
            });
        }

        [HttpGet]
        public IActionResult AcessoNegado()
        {
            Response.StatusCode = StatusCodes.Status403Forbidden;
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(LoginViewModel model)
        {
            if (ModelState.IsValid)
            {
                var result = await signInManager.PasswordSignInAsync(
                    model.Email,
                    model.Password,
                    model.RememberMe,
                    lockoutOnFailure: true);

                if (result.Succeeded)
                {
                    ViewData["usuario"] = model.Email.ToLower().ToString();
                    if (model.ReturnUrl is { Length: > 0 } destino && Url.IsLocalUrl(destino))
                        return LocalRedirect(destino);

                    return RedirectToAction("Index", "Home");
                }

                if (result.IsNotAllowed)
                {
                    ViewData["messagem"] =
                        "Confirme seu e-mail antes de entrar. Se não recebeu o link, solicite um novo.";
                    return View(model);
                }

                if (result.IsLockedOut)
                {
                    ViewData["messagem"] =
                        "Sua conta está temporariamente bloqueada após tentativas incorretas. Tente novamente em alguns minutos.";
                    ModelState.AddModelError(string.Empty, "Sua conta está temporariamente bloqueada.");
                    return View(model);
                }

                ViewData["messagem"] = "E-mail ou senha estão incorretos!";
                ModelState.AddModelError(string.Empty, "E-mail ou senha estão incorretos!");
                return View(model);
            }
            return View(model);
        }

        public IActionResult Register()
        { return View(); }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Register(RegisterViewModel model)
        {
            if (ModelState.IsValid)
            {
                var user = await userManager.FindByEmailAsync(model.Email);

                if (user == null)
                {
                    Users users = new Users { FullName = model.Name, Email = model.Email, UserName = model.Email };

                    await using var transaction = await userContext.Database.BeginTransactionAsync();
                    var result = await userManager.CreateAsync(users, model.Password);

                    if (result.Succeeded)
                    {
                        var roleResult = await userManager.AddToRoleAsync(users, PerfisAcesso.Consulta);
                        if (!roleResult.Succeeded)
                        {
                            logger.LogError("Não foi possível atribuir o perfil de consulta à nova conta: {Errors}",
                                string.Join(", ", roleResult.Errors.Select(error => error.Code)));
                            ModelState.AddModelError(string.Empty, "Não foi possível criar a conta. Tente novamente.");
                            return View(model);
                        }
                        await transaction.CommitAsync();
                        var emailSent = await TrySendConfirmationEmailAsync(users);
                        TempData["StatusMessage"] = emailSent
                            ? "Cadastro criado. Use o link de confirmação para liberar o acesso. Em Development sem SMTP, consulte os logs do WebApp."
                            : "A conta foi criada, mas não foi possível enviar o e-mail. Configure o envio ou solicite um novo link.";
                        TempData["StatusIsError"] = !emailSent;
                        return RedirectToAction(nameof(RegisterConfirmation));
                    }
                    else
                    {
                        ViewData["messagem"] = "Erro no processo de cadastro!";
                        foreach (var error in result.Errors)
                        {
                            ModelState.AddModelError(string.Empty, error.Description);
                        }
                        return View(model);
                    }
                }
                else
                {
                    ViewData["messagem"] = "Já existe um usuário cadastrado com o e-mail informado!";
                }
            }
            return View(model);
        }

        [HttpGet]
        public IActionResult RegisterConfirmation()
        {
            return View();
        }

        [HttpGet]
        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult ConfirmEmail(string? userId, string? code)
        {
            if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(code))
            {
                return BadRequest("O link de confirmação está incompleto.");
            }

            Response.Headers["Referrer-Policy"] = "no-referrer";
            return View(new ConfirmEmailViewModel { UserId = userId, Code = code });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public async Task<IActionResult> ConfirmEmail(ConfirmEmailViewModel model)
        {
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            var user = await userManager.FindByIdAsync(model.UserId);
            if (user == null)
            {
                ModelState.AddModelError(string.Empty, "O link é inválido ou expirou. Solicite uma nova confirmação.");
                return View(model);
            }

            if (await userManager.IsEmailConfirmedAsync(user))
            {
                TempData["StatusMessage"] = "Este endereço de e-mail já foi confirmado. Você já pode entrar.";
                return RedirectToAction(nameof(Login));
            }

            if (!TryDecodeToken(model.Code, out var token))
            {
                ModelState.AddModelError(string.Empty, "O link é inválido ou expirou. Solicite uma nova confirmação.");
                return View(model);
            }

            var result = await userManager.ConfirmEmailAsync(user, token);
            if (!result.Succeeded)
            {
                ModelState.AddModelError(string.Empty, "O link é inválido ou expirou. Solicite uma nova confirmação.");
                return View(model);
            }

            TempData["StatusMessage"] = "E-mail confirmado. Agora você já pode entrar e solicitar um token.";
            return RedirectToAction(nameof(Login));
        }

        [HttpGet]
        public IActionResult ResendConfirmation()
        {
            return View(new VerifyEmailViewModel());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ResendConfirmation(VerifyEmailViewModel model)
        {
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            var user = await userManager.FindByEmailAsync(model.Email);
            if (user != null && !await userManager.IsEmailConfirmedAsync(user))
            {
                _ = await TrySendConfirmationEmailAsync(user);
            }

            TempData["StatusMessage"] =
                "Se houver uma conta não confirmada para esse e-mail, enviaremos um novo link. " +
                "Se não receber a mensagem, tente novamente mais tarde ou contate o suporte.";
            return RedirectToAction(nameof(ResendConfirmation));
        }

        [HttpGet]
        public IActionResult VerifyEmail()
        { return View(); }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> VerifyEmail(VerifyEmailViewModel model)
        {
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            var user = await userManager.FindByEmailAsync(model.Email);
            if (user != null)
            {
                var token = await userManager.GeneratePasswordResetTokenAsync(user);
                var code = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
                var resetLink = Url.Action(
                    nameof(ChangePassword),
                    "Account",
                    new { email = model.Email, code },
                    Request.Scheme);

                if (resetLink == null)
                {
                    throw new InvalidOperationException("Não foi possível criar o link de redefinição de senha.");
                }

                try
                {
                    await accountEmailSender.SendPasswordResetAsync(
                        model.Email,
                        resetLink,
                        HttpContext.RequestAborted);
                }
                catch (SmtpException ex)
                {
                    logger.LogError(ex, "Não foi possível enviar o e-mail de redefinição de senha.");
                    ModelState.AddModelError(string.Empty, "Não foi possível enviar o e-mail. Tente novamente mais tarde.");
                    return View(model);
                }
                catch (InvalidOperationException ex)
                {
                    logger.LogError(ex, "A configuração de e-mail para redefinição de senha é inválida.");
                    ModelState.AddModelError(string.Empty, "A recuperação de senha está temporariamente indisponível.");
                    return View(model);
                }
            }

            TempData["StatusMessage"] =
                "Se houver uma conta com esse e-mail, enviaremos um link para redefinir sua senha.";
            return RedirectToAction(nameof(VerifyEmail));
        }

        [HttpGet]
        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult ChangePassword(string? email, string? code)
        {
            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(code))
            {
                return BadRequest("É necessário usar um link válido de redefinição de senha.");
            }

            Response.Headers["Referrer-Policy"] = "no-referrer";
            return View(new ChangePasswordViewModel { Email = email, Code = code });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public async Task<IActionResult> ChangePassword(ChangePasswordViewModel model)
        {
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            var user = await userManager.FindByEmailAsync(model.Email);
            if (user == null)
            {
                ModelState.AddModelError(string.Empty, "O link de redefinição de senha é inválido ou expirou.");
                return View(model);
            }

            if (!TryDecodeToken(model.Code, out var token))
            {
                ModelState.AddModelError(string.Empty, "O link de redefinição de senha é inválido ou expirou.");
                return View(model);
            }

            var result = await userManager.ResetPasswordAsync(user, token, model.NewPassword);
            if (!result.Succeeded)
            {
                ModelState.AddModelError(string.Empty, "A nova senha não atende aos requisitos de segurança.");
                return View(model);
            }

            await userManager.SetLockoutEndDateAsync(user, null);
            await userManager.ResetAccessFailedCountAsync(user);

            TempData["StatusMessage"] = "Sua senha foi redefinida. Agora você já pode entrar no sistema.";
            return RedirectToAction(nameof(Login));
        }

        private async Task<bool> TrySendConfirmationEmailAsync(Users user)
        {
            var token = await userManager.GenerateEmailConfirmationTokenAsync(user);
            var code = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
            var confirmationLink = Url.Action(
                nameof(ConfirmEmail),
                "Account",
                new { userId = user.Id, code },
                Request.Scheme);

            if (confirmationLink == null)
            {
                throw new InvalidOperationException("Não foi possível criar o link de confirmação de e-mail.");
            }

            try
            {
                await accountEmailSender.SendEmailConfirmationAsync(
                    user.Email!,
                    confirmationLink,
                    HttpContext.RequestAborted);
                return true;
            }
            catch (SmtpException ex)
            {
                logger.LogError(ex, "Não foi possível enviar o e-mail de confirmação.");
                return false;
            }
            catch (InvalidOperationException ex)
            {
                logger.LogError(ex, "A configuração de e-mail para confirmação é inválida.");
                return false;
            }
        }

        private static bool TryDecodeToken(string encodedToken, out string token)
        {
            try
            {
                token = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(encodedToken));
                return true;
            }
            catch (FormatException)
            {
                token = string.Empty;
                return false;
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            await signInManager.SignOutAsync();
            return RedirectToAction("Index", "Home");
        }
    }
}