using WebApp.Models;
using System.Security.Claims;

namespace WebApp.Services;

public interface IJwtTokenService
{
    Task<IssuedJwtToken> CreateTokenAsync(Users user);
    ClaimsPrincipal? ValidateToken(string token);
}

public sealed record IssuedJwtToken(string AccessToken, DateTime ExpiresAtUtc);
