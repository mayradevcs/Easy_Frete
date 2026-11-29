using System.Net;
using System.Net.Http.Json;
using EasyFrete.Api.Configuration;
using EasyFrete.Api.Data;
using EasyFrete.Api.Endpoints.Helpers;
using EasyFrete.Api.Models.Constants;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.JsonWebTokens;
using NUnit.Framework;

namespace EasyFrete.Api.Tests;

[TestFixture]
public sealed class RefreshTokenTests
{
    private const string RefreshPath = "/api/v1/auth/refresh";
    private TestWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;

    [SetUp]
    public void SetUp()
    {
        _factory = new TestWebApplicationFactory();
        _client = _factory.CreateClient();
    }

    [TearDown]
    public void TearDown()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    [Test]
    public async Task Login_ReturnsAccessToken15MinInBody_AndRefreshCookieHashedInDbWith8hCeiling()
    {
        var login = await LoginAdminAsync();
        Assert.That(login.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var accessToken = await AuthCookieTestHelper.ExtractAccessTokenAsync(login);
        var jwt = new JsonWebTokenHandler().ReadJsonWebToken(accessToken);
        Assert.That((jwt.ValidTo - jwt.IssuedAt).TotalMinutes, Is.EqualTo(15).Within(0.1));

        // Login no longer emits an access-token cookie; only the refresh cookie
        Assert.That(login.Headers.GetValues("Set-Cookie").Any(c => c.StartsWith("ef_access_token=")), Is.False);
        var refreshPair = AuthCookieTestHelper.ExtractRefreshCookie(login);
        var rawRefresh = refreshPair[(AuthConstants.RefreshCookieName.Length + 1)..];
        // 256 bits base64url = 43 chars
        Assert.That(rawRefresh.Length, Is.EqualTo(43));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var stored = await db.RefreshTokens.SingleAsync();
        Assert.That(stored.TokenHash, Is.Not.EqualTo(rawRefresh));
        Assert.That(stored.TokenHash, Is.EqualTo(Sha256Hex(rawRefresh)));
        Assert.That(stored.FamilyId, Is.Not.EqualTo(Guid.Empty));
        Assert.That(stored.RevokedAt, Is.Null);
        Assert.That((stored.ExpiresAt - stored.CreatedAt).TotalHours, Is.EqualTo(8).Within(0.001));
    }

    [Test]
    public async Task AccessToken_IsOnlyAcceptedViaBearerHeader()
    {
        var login = await LoginAdminAsync();
        var accessToken = await AuthCookieTestHelper.ExtractAccessTokenAsync(login);

        AuthCookieTestHelper.UseAccessToken(_client, accessToken);
        var withBearer = await _client.GetAsync("/api/v1/auth/me");
        Assert.That(withBearer.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // The legacy cookie transport is no longer accepted
        AuthCookieTestHelper.UseAccessToken(_client, null);
        _client.DefaultRequestHeaders.Add("Cookie", $"ef_access_token={accessToken}");
        var withCookie = await _client.GetAsync("/api/v1/auth/me");
        Assert.That(withCookie.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        // The refresh token is never valid as an access token
        var refreshPair = AuthCookieTestHelper.ExtractRefreshCookie(login);
        AuthCookieTestHelper.UseAccessToken(_client, refreshPair[(AuthConstants.RefreshCookieName.Length + 1)..]);
        var refreshAsBearer = await _client.GetAsync("/api/v1/auth/me");
        Assert.That(refreshAsBearer.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task ExpiredAccessToken_IsRejected_AndRefreshRotatesKeepingFamilyAndCeiling()
    {
        // Issue a token 1h in the past so it is already expired in real time
        _factory.Clock.Advance(TimeSpan.FromHours(-1));
        var login = await LoginAdminAsync();
        var expiredAccess = await AuthCookieTestHelper.ExtractAccessTokenAsync(login);
        var refreshPair = AuthCookieTestHelper.ExtractRefreshCookie(login);
        _factory.Clock.Advance(TimeSpan.FromHours(1));

        AuthCookieTestHelper.UseAccessToken(_client, expiredAccess);
        var expired = await _client.GetAsync("/api/v1/auth/me");
        Assert.That(expired.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        var refresh = await PostRefreshAsync(refreshPair);
        Assert.That(refresh.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var newAccess = await AuthCookieTestHelper.ExtractAccessTokenAsync(refresh);
        var newRefreshPair = AuthCookieTestHelper.ExtractRefreshCookie(refresh);
        Assert.That(newRefreshPair, Is.Not.EqualTo(refreshPair));
        Assert.That(newAccess, Is.Not.EqualTo(expiredAccess));

        AuthCookieTestHelper.UseAccessToken(_client, newAccess);
        var me = await _client.GetAsync("/api/v1/auth/me");
        Assert.That(me.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var tokens = await db.RefreshTokens.AsNoTracking().OrderBy(t => t.CreatedAt).ToListAsync();
        Assert.That(tokens, Has.Count.EqualTo(2));
        Assert.That(tokens[0].RevokedAt, Is.Not.Null, "Used token must be revoked immediately.");
        Assert.That(tokens[1].RevokedAt, Is.Null);
        Assert.That(tokens[1].FamilyId, Is.EqualTo(tokens[0].FamilyId));
        Assert.That(tokens[1].ExpiresAt, Is.EqualTo(tokens[0].ExpiresAt), "Rotation must not extend the ceiling.");
        Assert.That(tokens[1].TokenHash, Is.EqualTo(Sha256Hex(newRefreshPair[(AuthConstants.RefreshCookieName.Length + 1)..])));
    }

    [Test]
    public async Task ReusedRefreshToken_RevokesWholeFamily_ClearsCookie_AndReturns401()
    {
        var login = await LoginAdminAsync();
        var firstPair = AuthCookieTestHelper.ExtractRefreshCookie(login);

        var rotated = await PostRefreshAsync(firstPair);
        Assert.That(rotated.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var secondPair = AuthCookieTestHelper.ExtractRefreshCookie(rotated);

        // Attacker/replay presents the already revoked token
        var reuse = await PostRefreshAsync(firstPair);
        Assert.That(reuse.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        AssertRefreshCookieCleared(reuse);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.That(await db.RefreshTokens.AnyAsync(t => t.RevokedAt == null), Is.False,
                "Every token of the family must be revoked after reuse detection.");
        }

        // The legitimate (latest) token of the family is also dead now
        var legit = await PostRefreshAsync(secondPair);
        Assert.That(legit.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task ReuseDetection_DoesNotAffectOtherSessionFamilies()
    {
        var loginA = await LoginAdminAsync();
        var pairA = AuthCookieTestHelper.ExtractRefreshCookie(loginA);
        var loginB = await LoginAdminAsync();
        var pairB = AuthCookieTestHelper.ExtractRefreshCookie(loginB);

        Assert.That((await PostRefreshAsync(pairA)).StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That((await PostRefreshAsync(pairA)).StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        Assert.That((await PostRefreshAsync(pairB)).StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task ConcurrentRefreshWithSameToken_AtMostOneSucceeds()
    {
        var login = await LoginAdminAsync();
        var pair = AuthCookieTestHelper.ExtractRefreshCookie(login);

        var results = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => PostRefreshAsync(pair)));
        Assert.That(results.Count(r => r.StatusCode == HttpStatusCode.OK), Is.LessThanOrEqualTo(1));
        Assert.That(results.All(r => r.StatusCode is HttpStatusCode.OK or HttpStatusCode.Unauthorized), Is.True);
    }

    [Test]
    public async Task Refresh_RespectsHard8hCeiling_EvenWithRotations()
    {
        var login = await LoginAdminAsync();
        var pair = AuthCookieTestHelper.ExtractRefreshCookie(login);

        _factory.Clock.Advance(TimeSpan.FromHours(7));
        var at7h = await PostRefreshAsync(pair);
        Assert.That(at7h.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        pair = AuthCookieTestHelper.ExtractRefreshCookie(at7h);

        _factory.Clock.Advance(TimeSpan.FromMinutes(59));
        var at7h59 = await PostRefreshAsync(pair);
        Assert.That(at7h59.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        pair = AuthCookieTestHelper.ExtractRefreshCookie(at7h59);

        _factory.Clock.Advance(TimeSpan.FromMinutes(1).Add(TimeSpan.FromSeconds(1)));
        var after8h = await PostRefreshAsync(pair);
        Assert.That(after8h.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        AssertRefreshCookieCleared(after8h);
    }

    [Test]
    public async Task Refresh_WithoutCookieOrWithUnknownToken_Returns401()
    {
        var noCookie = await PostRefreshAsync(null);
        Assert.That(noCookie.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        var unknown = await PostRefreshAsync($"{AuthConstants.RefreshCookieName}=token-inexistente");
        Assert.That(unknown.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        AssertRefreshCookieCleared(unknown);
    }

    [Test]
    public async Task Refresh_ForRejectedUser_Returns401AndRevokesFamily()
    {
        var login = await LoginAdminAsync();
        var pair = AuthCookieTestHelper.ExtractRefreshCookie(login);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var admin = await db.Users.SingleAsync(u => u.Email == "admin@easyfrete.test");
            admin.Status = UserStatuses.Rejected;
            await db.SaveChangesAsync();
        }

        var refresh = await PostRefreshAsync(pair);
        Assert.That(refresh.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        using var verify = _factory.Services.CreateScope();
        var verifyDb = verify.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.That(await verifyDb.RefreshTokens.AnyAsync(t => t.RevokedAt == null), Is.False);
    }

    [TestCase("/api/v1/auth/logout")]
    [TestCase("/api/auth/logout")]
    public async Task Logout_RevokesRefreshTokenInDb_AndClearsCookie(string logoutPath)
    {
        var login = await LoginAdminAsync();
        var pair = AuthCookieTestHelper.ExtractRefreshCookie(login);

        AuthCookieTestHelper.UseAccessToken(_client, null);
        using var request = new HttpRequestMessage(HttpMethod.Post, logoutPath);
        request.Headers.Add("Cookie", pair);
        var logout = await _client.SendAsync(request);
        Assert.That(logout.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        AssertRefreshCookieCleared(logout);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var token = await db.RefreshTokens.SingleAsync();
            Assert.That(token.RevokedAt, Is.Not.Null);
        }

        var refreshAfterLogout = await PostRefreshAsync(pair);
        Assert.That(refreshAfterLogout.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task Cors_AllowsCredentialsOnlyForExplicitFrontendOrigin()
    {
        using var allowed = new HttpRequestMessage(HttpMethod.Options, RefreshPath);
        allowed.Headers.Add("Origin", "https://easyfrete.test");
        allowed.Headers.Add("Access-Control-Request-Method", "POST");
        var allowedRes = await _client.SendAsync(allowed);
        Assert.That(allowedRes.Headers.GetValues("Access-Control-Allow-Origin").Single(),
            Is.EqualTo("https://easyfrete.test"));
        Assert.That(allowedRes.Headers.GetValues("Access-Control-Allow-Credentials").Single(),
            Is.EqualTo("true"));

        using var denied = new HttpRequestMessage(HttpMethod.Options, RefreshPath);
        denied.Headers.Add("Origin", "https://evil.example");
        denied.Headers.Add("Access-Control-Request-Method", "POST");
        var deniedRes = await _client.SendAsync(denied);
        Assert.That(deniedRes.Headers.Contains("Access-Control-Allow-Origin"), Is.False);
        Assert.That(deniedRes.Headers.Contains("Access-Control-Allow-Credentials"), Is.False);
    }

    [Test]
    public void BuildRefreshCookieOptions_RespectsEnvironmentSecureFlag_AndEnforcesStrictSessionCookie()
    {
        var prodOpts = AuthSecurityHelpers.BuildRefreshCookieOptions(new StubHostEnvironment("Production"));
        Assert.That(prodOpts.HttpOnly, Is.True);
        Assert.That(prodOpts.Secure, Is.True);
        Assert.That(prodOpts.SameSite, Is.EqualTo(SameSiteMode.Strict));
        Assert.That(prodOpts.Path, Is.EqualTo(AuthConstants.RefreshCookiePath));
        Assert.That(prodOpts.Expires, Is.Null);
        Assert.That(prodOpts.MaxAge, Is.Null);

        var devOpts = AuthSecurityHelpers.BuildRefreshCookieOptions(new StubHostEnvironment("Development"));
        Assert.That(devOpts.HttpOnly, Is.True);
        Assert.That(devOpts.Secure, Is.False);
        Assert.That(devOpts.SameSite, Is.EqualTo(SameSiteMode.Strict));
        Assert.That(devOpts.Path, Is.EqualTo(AuthConstants.RefreshCookiePath));
        Assert.That(devOpts.Expires, Is.Null);
        Assert.That(devOpts.MaxAge, Is.Null);
    }

    [Test]
    public void ApiSettings_DefaultsJwtExpirationTo15Minutes_AndRejectsAbove15Minutes()
    {
        var defaultSettings = ApiSettings.FromEnvironment();
        Assert.That(defaultSettings.JwtExpirationMinutes, Is.EqualTo(15));

        foreach (var invalidMinutes in new[] { "16", "720" })
        {
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Jwt:ExpirationMinutes"] = invalidMinutes
                })
                .Build();

            Assert.Throws<InvalidOperationException>(() => ApiSettings.FromEnvironment(config));
        }
    }

    [Test]
    public async Task AdminRejectingApprovedUser_ImmediatelyRevokesActiveRefreshTokens_EvenIfReapprovedLater()
    {
        // Register and approve a target user
        await _client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            nome = "Usuario Alvo",
            email = "alvo.revogacao@easyfrete.test",
            password = "SenhaSegura123!"
        });

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var user = await db.Users.SingleAsync(u => u.Email == "alvo.revogacao@easyfrete.test");
            user.Status = UserStatuses.Approved;
            await db.SaveChangesAsync();
        }

        // Target user logs in and obtains an active Refresh Token
        var targetLogin = await _client.PostAsJsonAsync("/api/v1/auth/login", new
        {
            email = "alvo.revogacao@easyfrete.test",
            password = "SenhaSegura123!"
        });
        Assert.That(targetLogin.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var targetRefreshPair = AuthCookieTestHelper.ExtractRefreshCookie(targetLogin);

        // Master rejects the target user via admin endpoint
        var adminLogin = await LoginAdminAsync();
        var adminAccess = await AuthCookieTestHelper.ExtractAccessTokenAsync(adminLogin);
        AuthCookieTestHelper.UseAccessToken(_client, adminAccess);

        Guid targetId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            targetId = await db.Users
                .Where(u => u.Email == "alvo.revogacao@easyfrete.test")
                .Select(u => u.Id)
                .SingleAsync();
        }

        var rejectRes = await _client.PatchAsJsonAsync(
            $"/api/v1/admin/usuarios/{targetId}",
            new { status = UserStatuses.Rejected });
        Assert.That(rejectRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Verify all refresh tokens for this user were immediately revoked in DB
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.That(await db.RefreshTokens.AnyAsync(t => t.UserId == targetId && t.RevokedAt == null), Is.False);
        }

        // Even if the user is later re-approved, the old refresh token remains revoked (401)
        var reapproveRes = await _client.PatchAsJsonAsync(
            $"/api/v1/admin/usuarios/{targetId}",
            new { status = UserStatuses.Approved });
        Assert.That(reapproveRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        AuthCookieTestHelper.UseAccessToken(_client, null);
        var refreshRes = await PostRefreshAsync(targetRefreshPair);
        Assert.That(refreshRes.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    private sealed class StubHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "EasyFrete.Api";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private async Task<HttpResponseMessage> LoginAdminAsync()
    {
        AuthCookieTestHelper.UseAccessToken(_client, null);
        var login = await _client.PostAsJsonAsync("/api/v1/auth/login", new
        {
            email = "admin@easyfrete.test",
            password = "AdminTeste123!"
        });
        Assert.That(login.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        return login;
    }

    private async Task<HttpResponseMessage> PostRefreshAsync(string? cookiePair)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, RefreshPath);
        if (!string.IsNullOrEmpty(cookiePair))
        {
            request.Headers.Add("Cookie", cookiePair);
        }
        return await _client.SendAsync(request);
    }

    private static void AssertRefreshCookieCleared(HttpResponseMessage response)
    {
        Assert.That(response.Headers.TryGetValues("Set-Cookie", out var cookies), Is.True);
        var cleared = cookies!.FirstOrDefault(c =>
            c.StartsWith($"{AuthConstants.RefreshCookieName}=", StringComparison.Ordinal));
        Assert.That(cleared, Is.Not.Null);
        var lower = cleared!.ToLowerInvariant();
        Assert.That(lower, Does.Contain("expires=thu, 01 jan 1970"));
        Assert.That(lower, Does.Contain($"path={AuthConstants.RefreshCookiePath}"));
        Assert.That(lower, Does.Contain("samesite=strict"));
        Assert.That(lower, Does.Contain("httponly"));
    }

    private static string Sha256Hex(string value) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(value)))
            .ToLowerInvariant();
}
