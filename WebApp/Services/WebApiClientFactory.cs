using System.Net.Http.Headers;
using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using WebApp.Models;

namespace WebApp.Services;

public sealed class WebApiClientFactory(
    IHttpClientFactory httpClientFactory,
    IJwtTokenService jwtTokenService,
    UserManager<Users> userManager,
    IHttpContextAccessor httpContextAccessor)
{
    public async Task<HttpClient> CreateAsync()
    {
        var context = httpContextAccessor.HttpContext
            ?? throw new InvalidOperationException("O contexto HTTP não está disponível.");
        var userId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        var user = userId == null ? null : await userManager.FindByIdAsync(userId);
        if (user == null)
            throw new UnauthorizedAccessException("A conta autenticada não foi encontrada.");

        var token = await jwtTokenService.CreateTokenAsync(user);
        var client = httpClientFactory.CreateClient(WebApiClientSettings.ClientName);
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
        var correlationId = context.Request.Headers["X-Correlation-ID"].ToString();
        if (correlationId.Length is 0 or > 128
            || correlationId.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('.' or '_' or '-' or ':')))
            correlationId = context.TraceIdentifier;
        client.DefaultRequestHeaders.Add("X-Correlation-ID", correlationId);
        return client;
    }
}
