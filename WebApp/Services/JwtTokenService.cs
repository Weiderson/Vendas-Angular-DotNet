using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.Tokens;
using WebApp.Models;

namespace WebApp.Services;

public sealed class JwtTokenService : IJwtTokenService
{
    public static readonly TimeSpan TokenLifetime = TimeSpan.FromMinutes(15);

    private readonly UserManager<Users> _userManager;
    private readonly string _issuer;
    private readonly string _audience;
    private readonly SigningCredentials _signingCredentials;

    public JwtTokenService(IConfiguration configuration, UserManager<Users> userManager)
    {
        _userManager = userManager;
        _issuer = configuration["Jwt:Issuer"]
            ?? throw new InvalidOperationException("Jwt:Issuer is not configured.");
        _audience = configuration["Jwt:Audience"]
            ?? throw new InvalidOperationException("Jwt:Audience is not configured.");

        var configuredKey = configuration["Jwt:SigningKey"]
            ?? throw new InvalidOperationException(
                "Configure Jwt:SigningKey using User Secrets or an environment variable.");

        byte[] keyBytes;
        try
        {
            keyBytes = Convert.FromBase64String(configuredKey);
        }
        catch (FormatException ex)
        {
            throw new InvalidOperationException("Jwt:SigningKey must be a Base64-encoded key.", ex);
        }

        if (keyBytes.Length < 32)
        {
            throw new InvalidOperationException("Jwt:SigningKey must contain at least 256 bits.");
        }

        _signingCredentials = new SigningCredentials(
            new SymmetricSecurityKey(keyBytes),
            SecurityAlgorithms.HmacSha256);
    }

    public async Task<IssuedJwtToken> CreateTokenAsync(Users user)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (!user.EmailConfirmed)
        {
            throw new InvalidOperationException("A confirmed email is required to issue a JWT.");
        }

        var email = user.Email
            ?? throw new InvalidOperationException("A verified Identity email is required to issue a JWT.");
        var now = DateTime.UtcNow;
        var expiresAt = now.Add(TokenLifetime);
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id),
            new(JwtRegisteredClaimNames.Email, email),
            new(JwtRegisteredClaimNames.Name, user.FullName)
        };

        var roles = await _userManager.GetRolesAsync(user);
        claims.AddRange(roles.Select(role => new Claim(ClaimTypes.Role, role)));

        var token = new JwtSecurityToken(
            issuer: _issuer,
            audience: _audience,
            claims: claims,
            notBefore: now,
            expires: expiresAt,
            signingCredentials: _signingCredentials);

        return new IssuedJwtToken(
            new JwtSecurityTokenHandler().WriteToken(token),
            expiresAt);
    }

    public ClaimsPrincipal? ValidateToken(string token)
    {
        try
        {
            return new JwtSecurityTokenHandler().ValidateToken(token, new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = _issuer,
                ValidateAudience = true,
                ValidAudience = _audience,
                ValidateLifetime = true,
                RequireExpirationTime = true,
                RequireSignedTokens = true,
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = _signingCredentials.Key,
                ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                ClockSkew = TimeSpan.FromSeconds(30)
            }, out _);
        }
        catch (SecurityTokenException)
        {
            return null;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}
