using System.Security.Claims;
using System.Text;
using EasyFrete.Api.Data;
using EasyFrete.Api.Models.Constants;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace EasyFrete.Api.Configuration;

public static class AuthenticationConfiguration
{
    public static IServiceCollection AddEasyFreteAuthentication(
        this IServiceCollection services,
        ApiSettings settings)
    {
        services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.RequireHttpsMetadata = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    RoleClaimType = ClaimTypes.Role,
                    ValidateIssuer = true,
                    ValidIssuer = settings.JwtIssuer,
                    ValidateAudience = true,
                    ValidAudience = settings.JwtAudience,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(settings.JwtSecret)),
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    ClockSkew = TimeSpan.FromMinutes(1)
                };

                // The Access Token is accepted exclusively via "Authorization: Bearer" (default JwtBearer behavior).
                // Immediately revoke via SecurityStamp when the account is modified/deleted/reset.
                options.Events = new JwtBearerEvents
                {
                    OnTokenValidated = async context =>
                    {
                        var idClaim = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
                        var roleClaim = context.Principal?.FindFirstValue(ClaimTypes.Role);
                        var stampClaim = context.Principal?.FindFirstValue(AuthConstants.SecurityStampClaimType);

                        if (!Guid.TryParse(idClaim, out var userId) ||
                            string.IsNullOrWhiteSpace(roleClaim) ||
                            string.IsNullOrWhiteSpace(stampClaim))
                        {
                            context.Fail("Sessão inválida.");
                            return;
                        }

                        var db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
                        var user = await db.Users
                            .AsNoTracking()
                            .Where(u => u.Id == userId)
                            .Select(u => new { u.Role, u.Status, u.SecurityStamp })
                            .FirstOrDefaultAsync(context.HttpContext.RequestAborted);

                        if (user is null ||
                            user.Status != UserStatuses.Approved ||
                            !string.Equals(user.Role, roleClaim, StringComparison.Ordinal) ||
                            !string.Equals(user.SecurityStamp, stampClaim, StringComparison.Ordinal))
                        {
                            context.Fail("Sessão revogada. Faça login novamente.");
                        }
                    }
                };
            });

        return services;
    }
}
