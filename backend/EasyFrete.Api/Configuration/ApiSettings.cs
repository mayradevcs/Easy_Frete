using EasyFrete.Api.Models.Constants;
using Microsoft.Extensions.Configuration;

namespace EasyFrete.Api.Configuration;

public sealed class ApiSettings
{
    public string AdminEmail { get; init; } = string.Empty;
    public string AdminPassword { get; init; } = string.Empty;
    public string JwtSecret { get; init; } = string.Empty;
    public string JwtIssuer { get; init; } = "easyfrete-api";
    public string JwtAudience { get; init; } = "easyfrete-web";
    public int JwtExpirationMinutes { get; init; } = AuthConstants.MaxAccessTokenMinutes;
    public string ExternalCalcApiKey { get; init; } = string.Empty;
    public string SyncApiKey { get; init; } = string.Empty;
    public string SqlitePath { get; init; } = "data/easyfrete.db";

    // Email settings (exclusively for password reset) and reset policy
    public string FrontendBaseUrl { get; init; } = string.Empty;
    public string SmtpHost { get; init; } = string.Empty;
    public int SmtpPort { get; init; } = 587;
    public string SmtpUser { get; init; } = string.Empty;
    public string SmtpPassword { get; init; } = string.Empty;
    public string SmtpFromEmail { get; init; } = string.Empty;
    public string SmtpFromName { get; init; } = "Easy Frete";
    public bool? SmtpUseSsl { get; init; }
    public int PasswordResetTokenMinutes { get; init; } = 30;
    public int PasswordResetMaxAttempts { get; init; } = 2;
    public int PasswordResetLockoutHours { get; init; } = 24;

    public bool IsSmtpConfigured =>
        !string.IsNullOrWhiteSpace(SmtpHost) &&
        !string.IsNullOrWhiteSpace(SmtpFromEmail) &&
        !string.IsNullOrWhiteSpace(FrontendBaseUrl);

    public string NormalizedAdminEmail => AdminEmail.Trim().ToLowerInvariant();

    public static ApiSettings FromEnvironment(IConfiguration? configuration = null)
    {
        var errors = new List<string>();

        string GetRequired(string name)
        {
            var value = Environment.GetEnvironmentVariable(name);
            if (string.IsNullOrWhiteSpace(value))
            {
                errors.Add($"{name} not defined");
                return string.Empty;
            }
            return value.Trim();
        }

        string GetOptional(string name, string defaultValue)
        {
            var value = Environment.GetEnvironmentVariable(name);
            return string.IsNullOrWhiteSpace(value) ? defaultValue : value.Trim();
        }

        int GetOptionalInt(string name, int defaultValue, int min, int max)
        {
            var value = Environment.GetEnvironmentVariable(name);
            if (string.IsNullOrWhiteSpace(value))
                return defaultValue;
            if (!int.TryParse(value.Trim(), out var parsed) || parsed < min || parsed > max)
            {
                errors.Add($"{name} must be an integer between {min} and {max}");
                return defaultValue;
            }
            return parsed;
        }

        bool? GetOptionalBool(string name)
        {
            var value = Environment.GetEnvironmentVariable(name);
            if (string.IsNullOrWhiteSpace(value))
                return null;
            if (!bool.TryParse(value.Trim(), out var parsed))
            {
                errors.Add($"{name} must be 'true' or 'false'");
                return null;
            }
            return parsed;
        }

        var frontendBaseUrl = GetOptional("FRONTEND_BASE_URL", string.Empty).TrimEnd('/');
        if (!string.IsNullOrEmpty(frontendBaseUrl) &&
            (!Uri.TryCreate(frontendBaseUrl, UriKind.Absolute, out var uri) ||
             (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)))
        {
            errors.Add("FRONTEND_BASE_URL must be a valid HTTP/HTTPS URL");
        }

        // Access Token (JWT) is short-lived: at most 15 minutes. Session continuity is provided by the Refresh Token.
        var jwtExpirationMinutes = AuthConstants.MaxAccessTokenMinutes;
        var jwtExpRaw = configuration?["Jwt:ExpirationMinutes"]
            ?? Environment.GetEnvironmentVariable("JWT_EXPIRATION_MINUTES");
        if (!string.IsNullOrWhiteSpace(jwtExpRaw))
        {
            if (!int.TryParse(jwtExpRaw.Trim(), out var parsedExp) ||
                parsedExp < 1 ||
                parsedExp > AuthConstants.MaxAccessTokenMinutes)
            {
                errors.Add($"Jwt:ExpirationMinutes must be an integer between 1 and {AuthConstants.MaxAccessTokenMinutes}");
            }
            else
            {
                jwtExpirationMinutes = parsedExp;
            }
        }

        var settings = new ApiSettings
        {
            AdminEmail = GetRequired("ADMIN_EMAIL"),
            AdminPassword = GetRequired("ADMIN_PASSWORD"),
            JwtSecret = GetRequired("JWT_SECRET"),
            ExternalCalcApiKey = GetRequired("EXTERNAL_CALC_API_KEY"),
            SyncApiKey = GetRequired("SYNC_API_KEY"),
            JwtIssuer = GetOptional("JWT_ISSUER", "easyfrete-api"),
            JwtAudience = GetOptional("JWT_AUDIENCE", "easyfrete-web"),
            JwtExpirationMinutes = jwtExpirationMinutes,
            SqlitePath = GetOptional("SQLITE_PATH", "data/easyfrete.db"),
            FrontendBaseUrl = frontendBaseUrl,
            SmtpHost = GetOptional("SMTP_HOST", string.Empty),
            SmtpPort = GetOptionalInt("SMTP_PORT", 587, 1, 65535),
            SmtpUser = GetOptional("SMTP_USER", string.Empty),
            SmtpPassword = GetOptional("SMTP_PASSWORD", string.Empty),
            SmtpFromEmail = GetOptional("SMTP_FROM_EMAIL", string.Empty),
            SmtpFromName = GetOptional("SMTP_FROM_NAME", "Easy Frete"),
            SmtpUseSsl = GetOptionalBool("SMTP_USE_SSL"),
            PasswordResetTokenMinutes = GetOptionalInt("PASSWORD_RESET_TOKEN_MINUTES", 30, 5, 120),
            PasswordResetMaxAttempts = GetOptionalInt("PASSWORD_RESET_MAX_ATTEMPTS", 2, 1, 10),
            PasswordResetLockoutHours = GetOptionalInt("PASSWORD_RESET_LOCKOUT_HOURS", 24, 1, 168)
        };

        if (settings.JwtSecret.Length > 0 && settings.JwtSecret.Length < 32)
        {
            errors.Add("JWT_SECRET must be at least 32 characters long");
        }

        if (errors.Count > 0)
        {
            throw new InvalidOperationException(
                "Invalid configuration (.env / environment variables): " + string.Join("; ", errors) + ".");
        }

        return settings;
    }
}
