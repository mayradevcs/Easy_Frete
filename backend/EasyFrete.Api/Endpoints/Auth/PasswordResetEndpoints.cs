using EasyFrete.Api.Configuration;
using EasyFrete.Api.Data;
using EasyFrete.Api.DTOs.Auth;
using EasyFrete.Api.DTOs.Common;
using EasyFrete.Api.Endpoints.Helpers;
using EasyFrete.Api.Models.Constants;
using EasyFrete.Api.Models.Entities;
using EasyFrete.Api.Services.Email;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace EasyFrete.Api.Endpoints.Auth;

public static class PasswordResetEndpoints
{
    private const string GenericForgotPasswordMessage =
        "Se o e-mail estiver cadastrado e com acesso aprovado, enviaremos um link para redefinir sua senha.";

    public static void MapPasswordResetEndpoints(this RouteGroupBuilder api)
    {
        api.MapPost("/auth/forgot-password", ForgotPassword)
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitingConfiguration.PasswordResetPolicy);

        api.MapGet("/auth/reset-password/validate", ValidateResetToken)
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitingConfiguration.AuthPolicy);

        api.MapPost("/auth/reset-password", ResetPassword)
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitingConfiguration.AuthPolicy);
    }

    private static async Task<IResult> ForgotPassword(
        ForgotPasswordRequest? request,
        AppDbContext db,
        ApiSettings settings,
        IPasswordResetEmailSender emailSender,
        TimeProvider clock,
        ILoggerFactory loggerFactory,
        CancellationToken ct)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.Email))
        {
            return TypedResults.BadRequest(new ErrorResponse("Informe o e-mail cadastrado."));
        }

        var email = request.Email.Trim().ToLowerInvariant();
        if (email.Length > AuthConstants.MaxEmailLength || !AuthSecurityHelpers.IsValidEmail(email))
        {
            return TypedResults.BadRequest(new ErrorResponse("Informe um e-mail válido."));
        }

        if (!emailSender.IsConfigured)
        {
            return TypedResults.Json(
                new ErrorResponse("Serviço de envio de e-mail não configurado no servidor."),
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var emailHash = AuthSecurityHelpers.ComputeSha256Hex(email);
        var lockoutWindow = TimeSpan.FromHours(settings.PasswordResetLockoutHours);

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var throttle = await db.PasswordResetThrottles
            .FirstOrDefaultAsync(c => c.EmailHash == emailHash, ct);

        if (throttle is not null && throttle.LockedUntil.HasValue && throttle.LockedUntil.Value > now)
        {
            var lockedUntilUtc = DateTime.SpecifyKind(throttle.LockedUntil.Value, DateTimeKind.Utc);
            return TypedResults.Json(
                new ForgotPasswordBlockedResponse(
                    $"Limite de {settings.PasswordResetMaxAttempts} envios atingido. Por segurança, novos envios para este e-mail estão bloqueados por {settings.PasswordResetLockoutHours} horas.",
                    lockedUntilUtc),
                statusCode: StatusCodes.Status429TooManyRequests);
        }

        if (throttle is null)
        {
            throttle = new PasswordResetThrottle
            {
                EmailHash = emailHash,
                AttemptsInWindow = 1,
                FirstAttemptAt = now,
                LastAttemptAt = now
            };
            db.PasswordResetThrottles.Add(throttle);
        }
        else
        {
            var windowExpired =
                (throttle.LockedUntil.HasValue && throttle.LockedUntil.Value <= now) ||
                (now - throttle.FirstAttemptAt) >= lockoutWindow;

            if (windowExpired)
            {
                throttle.AttemptsInWindow = 1;
                throttle.FirstAttemptAt = now;
                throttle.LockedUntil = null;
            }
            else
            {
                throttle.AttemptsInWindow++;
            }

            throttle.LastAttemptAt = now;
        }

        if (throttle.AttemptsInWindow >= settings.PasswordResetMaxAttempts)
        {
            throttle.LockedUntil = now.Add(lockoutWindow);
        }

        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email, ct);

        // Only approved, non-Master accounts receive reset links (Master is managed exclusively via .env).
        // Response stays identical to prevent account enumeration.
        if (user is not null &&
            user.Status == UserStatuses.Approved &&
            user.Role != UserRoles.Master)
        {
            var openTokens = await db.PasswordResetTokens
                .Where(t => t.UserId == user.Id && t.UsedAt == null && t.RevokedAt == null)
                .ToListAsync(ct);

            foreach (var oldToken in openTokens)
            {
                oldToken.RevokedAt = now;
            }

            var rawToken = AuthSecurityHelpers.GenerateSecureToken();
            var tokenHash = AuthSecurityHelpers.ComputeSha256Hex(rawToken);
            var expiresAt = now.AddMinutes(settings.PasswordResetTokenMinutes);

            db.PasswordResetTokens.Add(new PasswordResetToken
            {
                UserId = user.Id,
                TokenHash = tokenHash,
                CreatedAt = now,
                ExpiresAt = expiresAt
            });

            var resetUrl = $"{settings.FrontendBaseUrl}/?reset={Uri.EscapeDataString(rawToken)}";

            try
            {
                await emailSender.SendPasswordResetEmailAsync(
                    user.Email,
                    user.Name,
                    resetUrl,
                    settings.PasswordResetTokenMinutes,
                    ct);
            }
            catch (Exception ex)
            {
                var logger = loggerFactory.CreateLogger("PasswordReset");
                logger.LogError(ex, "Failed to send password reset email via SMTP.");
                await tx.RollbackAsync(ct);
                return TypedResults.Json(
                    new ErrorResponse("Não foi possível enviar o e-mail de redefinição no momento. Tente novamente mais tarde."),
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }
        }

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return TypedResults.Ok(new MessageResponse(GenericForgotPasswordMessage));
    }

    private static async Task<IResult> ValidateResetToken(
        string? token,
        AppDbContext db,
        TimeProvider clock,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return TypedResults.BadRequest(new ErrorResponse("Link de redefinição inválido ou expirado."));
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var tokenHash = AuthSecurityHelpers.ComputeSha256Hex(token.Trim());

        var record = await db.PasswordResetTokens
            .AsNoTracking()
            .Include(t => t.User)
            .FirstOrDefaultAsync(t => t.TokenHash == tokenHash, ct);

        if (!IsValidResetRecord(record, now))
        {
            return TypedResults.BadRequest(new ErrorResponse("Link de redefinição inválido ou expirado."));
        }

        return TypedResults.Ok(new ResetTokenValidationResponse(
            true,
            DateTime.SpecifyKind(record!.ExpiresAt, DateTimeKind.Utc)));
    }

    private static async Task<IResult> ResetPassword(
        ResetPasswordRequest? request,
        AppDbContext db,
        TimeProvider clock,
        CancellationToken ct)
    {
        if (request is null ||
            string.IsNullOrWhiteSpace(request.Token) ||
            string.IsNullOrWhiteSpace(request.NewPassword))
        {
            return TypedResults.BadRequest(new ErrorResponse("Informe o token e a nova senha."));
        }

        if (request.NewPassword.Length < AuthConstants.MinPasswordLength)
            return TypedResults.BadRequest(new ErrorResponse($"A senha deve ter pelo menos {AuthConstants.MinPasswordLength} caracteres."));
        if (request.NewPassword.Length > AuthConstants.MaxPasswordLength)
            return TypedResults.BadRequest(new ErrorResponse($"A senha excede o máximo de {AuthConstants.MaxPasswordLength} caracteres."));

        var now = clock.GetUtcNow().UtcDateTime;
        var tokenHash = AuthSecurityHelpers.ComputeSha256Hex(request.Token.Trim());

        var record = await db.PasswordResetTokens
            .Include(t => t.User)
            .FirstOrDefaultAsync(t => t.TokenHash == tokenHash, ct);

        if (!IsValidResetRecord(record, now))
        {
            return TypedResults.BadRequest(new ErrorResponse("Link de redefinição inválido ou expirado."));
        }

        var user = record!.User!;
        var passwordHasher = new PasswordHasher<User>();
        user.PasswordHash = passwordHasher.HashPassword(user, request.NewPassword);
        user.SecurityStamp = Guid.NewGuid().ToString("N");
        user.UpdatedAt = now;
        record.UsedAt = now;

        var otherTokens = await db.PasswordResetTokens
            .Where(t => t.UserId == record.UserId &&
                        t.Id != record.Id &&
                        t.UsedAt == null &&
                        t.RevokedAt == null)
            .ToListAsync(ct);

        foreach (var other in otherTokens)
        {
            other.RevokedAt = now;
        }

        // Password changed: end every active session (Refresh Token families) of this user.
        var activeRefreshTokens = await db.RefreshTokens
            .Where(t => t.UserId == record.UserId && t.RevokedAt == null)
            .ToListAsync(ct);

        foreach (var refreshToken in activeRefreshTokens)
        {
            refreshToken.RevokedAt = now;
        }

        await db.SaveChangesAsync(ct);

        return TypedResults.Ok(new MessageResponse("Senha redefinida com sucesso. Você já pode entrar com a nova senha."));
    }

    private static bool IsValidResetRecord(PasswordResetToken? record, DateTime utcNow) =>
        record is not null &&
        record.UsedAt is null &&
        record.RevokedAt is null &&
        record.ExpiresAt > utcNow &&
        record.User is not null &&
        record.User.Status == UserStatuses.Approved &&
        record.User.Role != UserRoles.Master;
}
