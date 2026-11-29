using System.Net.Mail;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using EasyFrete.Api.Configuration;
using EasyFrete.Api.Models.Constants;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace EasyFrete.Api.Endpoints.Helpers;

internal static class AuthSecurityHelpers
{
    public static string CreateAccessToken(
        Guid userId,
        string name,
        string email,
        string role,
        string securityStamp,
        ApiSettings settings,
        DateTime utcNow)
    {
        var expiresAt = utcNow.AddMinutes(settings.JwtExpirationMinutes);
        var descriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
                new Claim(ClaimTypes.Name, name),
                new Claim(AuthConstants.EmailClaimType, email),
                new Claim(ClaimTypes.Role, role),
                new Claim(AuthConstants.SecurityStampClaimType, securityStamp),
                new Claim(AuthConstants.JwtIdClaimType, Guid.NewGuid().ToString("N"))
            ]),
            Issuer = settings.JwtIssuer,
            Audience = settings.JwtAudience,
            NotBefore = utcNow,
            IssuedAt = utcNow,
            Expires = expiresAt,
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(settings.JwtSecret)),
                SecurityAlgorithms.HmacSha256)
        };

        return new JsonWebTokenHandler().CreateToken(descriptor);
    }

    // Refresh Token cookie: HttpOnly, Secure (except local Development over HTTP), SameSite=Strict,
    // Path restricted to the auth routes and Session Cookie (no Expires/MaxAge): discarded when the browser closes.
    // The hard 8h ceiling is enforced in the database (RefreshToken.ExpiresAt).
    public static CookieOptions BuildRefreshCookieOptions(IHostEnvironment env) => new()
    {
        HttpOnly = true,
        Secure = !env.IsDevelopment(),
        SameSite = SameSiteMode.Strict,
        Path = AuthConstants.RefreshCookiePath,
        IsEssential = true
    };

    public static bool IsValidEmail(string email)
    {
        try
        {
            return MailAddress.TryCreate(email, out var address) &&
                   string.Equals(address.Address, email, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    public static string GenerateSecureToken()
    {
        Span<byte> bytes = stackalloc byte[32];
        RandomNumberGenerator.Fill(bytes);
        return WebEncoders.Base64UrlEncode(bytes);
    }

    public static string ComputeSha256Hex(string value)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(value));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
