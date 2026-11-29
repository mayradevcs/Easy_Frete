using System.Security.Claims;
using EasyFrete.Api.Configuration;
using EasyFrete.Api.Data;
using EasyFrete.Api.DTOs.Auth;
using EasyFrete.Api.DTOs.Common;
using EasyFrete.Api.Endpoints.Helpers;
using EasyFrete.Api.Models.Constants;
using EasyFrete.Api.Models.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace EasyFrete.Api.Endpoints.Auth;

public static class AuthSessionEndpoints
{
    public static void MapAuthSessionEndpoints(this RouteGroupBuilder api, ApiSettings settings)
    {
        api.MapPost("/auth/register", Register)
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitingConfiguration.AuthPolicy);

        api.MapPost("/auth/login", (
                LoginRequest? request,
                HttpContext http,
                IHostEnvironment env,
                AppDbContext db,
                TimeProvider clock,
                CancellationToken ct) =>
                Login(request, http, env, db, settings, clock, ct))
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitingConfiguration.AuthPolicy);

        api.MapPost("/auth/refresh", (
                HttpContext http,
                IHostEnvironment env,
                AppDbContext db,
                TimeProvider clock,
                CancellationToken ct) =>
                Refresh(http, env, db, settings, clock, ct))
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitingConfiguration.ApiPolicy);

        api.MapPost("/auth/logout", Logout)
            .AllowAnonymous();

        api.MapGet("/auth/me", GetCurrentUser)
            .RequireAuthorization()
            .RequireRateLimiting(RateLimitingConfiguration.ApiPolicy);
    }

    private static async Task<IResult> Register(
        RegisterRequest? request,
        AppDbContext db,
        TimeProvider clock,
        CancellationToken ct)
    {
        if (request is null ||
            string.IsNullOrWhiteSpace(request.Name) ||
            string.IsNullOrWhiteSpace(request.Email) ||
            string.IsNullOrWhiteSpace(request.Password))
        {
            return TypedResults.BadRequest(new ErrorResponse("Preencha nome, e-mail e senha."));
        }

        var name = request.Name.Trim();
        var email = request.Email.Trim().ToLowerInvariant();
        if (name.Length > AuthConstants.MaxNameLength)
            return TypedResults.BadRequest(new ErrorResponse($"Nome excede {AuthConstants.MaxNameLength} caracteres."));
        if (email.Length > AuthConstants.MaxEmailLength)
            return TypedResults.BadRequest(new ErrorResponse($"E-mail excede {AuthConstants.MaxEmailLength} caracteres."));
        if (!AuthSecurityHelpers.IsValidEmail(email))
            return TypedResults.BadRequest(new ErrorResponse("Informe um e-mail válido."));
        if (request.Password.Length < AuthConstants.MinPasswordLength)
            return TypedResults.BadRequest(new ErrorResponse($"A senha deve ter pelo menos {AuthConstants.MinPasswordLength} caracteres."));
        if (request.Password.Length > AuthConstants.MaxPasswordLength)
            return TypedResults.BadRequest(new ErrorResponse($"A senha excede o máximo de {AuthConstants.MaxPasswordLength} caracteres."));
        if (await db.Users.AnyAsync(u => u.Email == email, ct))
            return TypedResults.Conflict(new ErrorResponse("Este e-mail já está cadastrado."));

        var now = clock.GetUtcNow().UtcDateTime;
        var user = new User
        {
            Name = name,
            Email = email,
            Role = UserRoles.User,
            Status = UserStatuses.Pending,
            SecurityStamp = Guid.NewGuid().ToString("N"),
            CreatedAt = now
        };
        var passwordHasher = new PasswordHasher<User>();
        user.PasswordHash = passwordHasher.HashPassword(user, request.Password);

        db.Users.Add(user);

        // Notify approved Master and Admin users about the new pending registration (no confirmation email sent).
        var recipientIds = await db.Users
            .AsNoTracking()
            .Where(u => u.Status == UserStatuses.Approved &&
                        (u.Role == UserRoles.Master || u.Role == UserRoles.Admin))
            .Select(u => u.Id)
            .ToListAsync(ct);

        foreach (var recipientId in recipientIds)
        {
            db.Notifications.Add(new Notification
            {
                RecipientId = recipientId,
                Type = NotificationTypes.PendingRegistration,
                Title = "Novo cadastro pendente",
                Message = $"{user.Name} ({user.Email}) solicitou acesso e aguarda aprovação.",
                ReferenceId = user.Id,
                IsRead = false,
                CreatedAt = now
            });
        }

        await db.SaveChangesAsync(ct);

        return TypedResults.Created(
            $"/api/v1/admin/usuarios/{user.Id}",
            new UserSummaryResponse(user.Id, user.Name, user.Email, user.Role, user.Status));
    }

    private static async Task<IResult> Login(
        LoginRequest? request,
        HttpContext http,
        IHostEnvironment env,
        AppDbContext db,
        ApiSettings settings,
        TimeProvider clock,
        CancellationToken ct)
    {
        if (request is null ||
            string.IsNullOrWhiteSpace(request.Email) ||
            string.IsNullOrWhiteSpace(request.Password))
        {
            return TypedResults.Json(
                new ErrorResponse("Credenciais inválidas."),
                statusCode: StatusCodes.Status401Unauthorized);
        }

        var email = request.Email.Trim().ToLowerInvariant();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email, ct);
        if (user is null)
        {
            return TypedResults.Json(
                new ErrorResponse("Credenciais inválidas."),
                statusCode: StatusCodes.Status401Unauthorized);
        }

        var passwordHasher = new PasswordHasher<User>();
        var verification = passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);
        if (verification == PasswordVerificationResult.Failed)
        {
            return TypedResults.Json(
                new ErrorResponse("Credenciais inválidas."),
                statusCode: StatusCodes.Status401Unauthorized);
        }

        if (user.Status == UserStatuses.Pending)
        {
            return TypedResults.Json(
                new ErrorResponse("Sua conta está pendente e aguarda aprovação do administrador."),
                statusCode: StatusCodes.Status403Forbidden);
        }

        if (user.Status == UserStatuses.Rejected)
        {
            return TypedResults.Json(
                new ErrorResponse("Seu acesso foi rejeitado e não está liberado."),
                statusCode: StatusCodes.Status403Forbidden);
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var token = AuthSecurityHelpers.CreateAccessToken(
            user.Id,
            user.Name,
            user.Email,
            user.Role,
            user.SecurityStamp,
            settings,
            now);

        // New session family with a hard 8h ceiling stored in the database.
        var rawRefreshToken = AuthSecurityHelpers.GenerateSecureToken();
        db.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = AuthSecurityHelpers.ComputeSha256Hex(rawRefreshToken),
            FamilyId = Guid.CreateVersion7(),
            CreatedAt = now,
            ExpiresAt = now.AddHours(AuthConstants.RefreshTokenLifetimeHours)
        });
        await db.SaveChangesAsync(ct);

        http.Response.Cookies.Append(
            AuthConstants.RefreshCookieName,
            rawRefreshToken,
            AuthSecurityHelpers.BuildRefreshCookieOptions(env));

        return TypedResults.Ok(new LoginResponse(
            new UserSummaryResponse(user.Id, user.Name, user.Email, user.Role, user.Status),
            token));
    }

    private static async Task<IResult> Refresh(
        HttpContext http,
        IHostEnvironment env,
        AppDbContext db,
        ApiSettings settings,
        TimeProvider clock,
        CancellationToken ct)
    {
        if (!http.Request.Cookies.TryGetValue(AuthConstants.RefreshCookieName, out var rawToken) ||
            string.IsNullOrWhiteSpace(rawToken))
        {
            return SessionExpired(http, env);
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var tokenHash = AuthSecurityHelpers.ComputeSha256Hex(rawToken.Trim());
        var current = await db.RefreshTokens
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.TokenHash == tokenHash, ct);

        if (current is null)
        {
            return SessionExpired(http, env);
        }

        // Reuse detection: an already revoked token was presented again -> revoke the whole family.
        if (current.RevokedAt is not null)
        {
            await RevokeFamilyAsync(db, current.FamilyId, now, ct);
            return SessionExpired(http, env);
        }

        if (current.ExpiresAt <= now)
        {
            return SessionExpired(http, env);
        }

        var user = await db.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == current.UserId, ct);

        if (user is null || user.Status != UserStatuses.Approved)
        {
            await RevokeFamilyAsync(db, current.FamilyId, now, ct);
            return SessionExpired(http, env);
        }

        // Atomic rotation inside a DB transaction so a concurrent reuse check cannot
        // observe the revoked token before the rotated replacement is persisted.
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var consumed = await db.RefreshTokens
            .Where(t => t.Id == current.Id && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), ct);

        if (consumed == 0)
        {
            await tx.RollbackAsync(ct);
            await RevokeFamilyAsync(db, current.FamilyId, now, ct);
            return SessionExpired(http, env);
        }

        var newRawToken = AuthSecurityHelpers.GenerateSecureToken();
        db.RefreshTokens.Add(new RefreshToken
        {
            UserId = current.UserId,
            TokenHash = AuthSecurityHelpers.ComputeSha256Hex(newRawToken),
            FamilyId = current.FamilyId,
            CreatedAt = now,
            // Keep the original ceiling of the session (no extension on rotation).
            ExpiresAt = current.ExpiresAt
        });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        var accessToken = AuthSecurityHelpers.CreateAccessToken(
            user.Id,
            user.Name,
            user.Email,
            user.Role,
            user.SecurityStamp,
            settings,
            now);

        http.Response.Cookies.Append(
            AuthConstants.RefreshCookieName,
            newRawToken,
            AuthSecurityHelpers.BuildRefreshCookieOptions(env));

        return TypedResults.Ok(new LoginResponse(
            new UserSummaryResponse(user.Id, user.Name, user.Email, user.Role, user.Status),
            accessToken));
    }

    internal static async Task<IResult> Logout(
        HttpContext http,
        IHostEnvironment env,
        AppDbContext db,
        TimeProvider clock,
        CancellationToken ct)
    {
        if (http.Request.Cookies.TryGetValue(AuthConstants.RefreshCookieName, out var rawToken) &&
            !string.IsNullOrWhiteSpace(rawToken))
        {
            var tokenHash = AuthSecurityHelpers.ComputeSha256Hex(rawToken.Trim());
            var familyId = await db.RefreshTokens
                .AsNoTracking()
                .Where(t => t.TokenHash == tokenHash)
                .Select(t => (Guid?)t.FamilyId)
                .FirstOrDefaultAsync(ct);

            if (familyId is not null)
            {
                await RevokeFamilyAsync(db, familyId.Value, clock.GetUtcNow().UtcDateTime, ct);
            }
        }

        http.Response.Cookies.Delete(
            AuthConstants.RefreshCookieName,
            AuthSecurityHelpers.BuildRefreshCookieOptions(env));

        return TypedResults.Ok(new MessageResponse("Sessão encerrada com sucesso."));
    }

    private static Task<int> RevokeFamilyAsync(AppDbContext db, Guid familyId, DateTime now, CancellationToken ct) =>
        db.RefreshTokens
            .Where(t => t.FamilyId == familyId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), ct);

    private static IResult SessionExpired(HttpContext http, IHostEnvironment env)
    {
        http.Response.Cookies.Delete(
            AuthConstants.RefreshCookieName,
            AuthSecurityHelpers.BuildRefreshCookieOptions(env));

        return TypedResults.Json(
            new ErrorResponse("Sessão expirada. Faça login novamente."),
            statusCode: StatusCodes.Status401Unauthorized);
    }

    private static async Task<IResult> GetCurrentUser(
        HttpContext http,
        AppDbContext db,
        CancellationToken ct)
    {
        var idClaim = http.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(idClaim, out var userId))
        {
            return TypedResults.Json(
                new ErrorResponse("Sessão inválida."),
                statusCode: StatusCodes.Status401Unauthorized);
        }

        var user = await db.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new UserSummaryResponse(u.Id, u.Name, u.Email, u.Role, u.Status))
            .FirstOrDefaultAsync(ct);

        if (user is null)
        {
            return TypedResults.Json(
                new ErrorResponse("Sessão inválida."),
                statusCode: StatusCodes.Status401Unauthorized);
        }

        return TypedResults.Ok(user);
    }
}
