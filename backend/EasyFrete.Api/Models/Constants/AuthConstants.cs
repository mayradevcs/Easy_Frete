namespace EasyFrete.Api.Models.Constants;

public static class AuthConstants
{
    public const string RefreshCookieName = "ef_refresh_token";
    // Real prefix of the authentication routes; the refresh cookie is only sent to this path.
    public const string RefreshCookiePath = "/api/v1/auth";
    // Hard ceiling of a session (refresh token family), validated in the database.
    public const int RefreshTokenLifetimeHours = 8;
    public const int MaxAccessTokenMinutes = 15;
    public const string SecurityStampClaimType = "sst";
    public const string JwtIdClaimType = "jti";
    public const string EmailClaimType = "email";
    public const string LegacySecurityStamp = "legacy-stamp";
    public const string ApiKeyHeaderName = "X-Api-Key";
    public const string AuthorizationHeaderName = "Authorization";
    public const int MinPasswordLength = 8;
    public const int MaxPasswordLength = 128;
    public const int MaxNameLength = 120;
    public const int MaxEmailLength = 180;
}

public static class UserRoles
{
    public const string Master = "Master";
    public const string Admin = "Admin";
    public const string User = "User";
}

public static class UserStatuses
{
    public const string Pending = "Pendente";
    public const string Approved = "Aprovado";
    public const string Rejected = "Rejeitado";
}
