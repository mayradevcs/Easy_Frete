using System.Net.Http.Headers;
using System.Text.Json;
using EasyFrete.Api.Configuration;
using EasyFrete.Api.Data;
using EasyFrete.Api.Models.Constants;
using EasyFrete.Api.Services.Email;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NUnit.Framework;

namespace EasyFrete.Api.Tests;

public static class AuthCookieTestHelper
{
    // Login/refresh returns the Access Token (JWT) in the JSON body; it must be sent via "Authorization: Bearer".
    public static async Task<string> ExtractAccessTokenAsync(HttpResponseMessage response)
    {
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(json.RootElement.TryGetProperty("accessToken", out var tokenElement), Is.True,
            "Login/refresh must return accessToken in the body.");
        var token = tokenElement.GetString();
        Assert.That(token, Is.Not.Null.And.Not.Empty);
        return token!;
    }

    // Refresh Token cookie: HttpOnly, Secure, SameSite=Strict, Path=/api/v1/auth, Session Cookie.
    public static string ExtractRefreshCookie(HttpResponseMessage response)
    {
        Assert.That(response.Headers.TryGetValues("Set-Cookie", out var cookies), Is.True,
            "Login/refresh must emit a Set-Cookie header.");

        var refreshCookie = cookies!.FirstOrDefault(c =>
            c.StartsWith($"{AuthConstants.RefreshCookieName}=", StringComparison.Ordinal));
        Assert.That(refreshCookie, Is.Not.Null,
            $"Cookie {AuthConstants.RefreshCookieName} not found in Set-Cookie.");

        var lower = refreshCookie!.ToLowerInvariant();
        Assert.That(lower, Does.Contain("httponly"));
        Assert.That(lower, Does.Contain("secure"));
        Assert.That(lower, Does.Contain("samesite=strict"));
        Assert.That(lower, Does.Contain($"path={AuthConstants.RefreshCookiePath}"));
        Assert.That(lower, Does.Not.Contain("expires="));
        Assert.That(lower, Does.Not.Contain("max-age="));

        var pair = refreshCookie.Split(';', 2)[0];
        Assert.That(pair.Length, Is.GreaterThan(AuthConstants.RefreshCookieName.Length + 1));
        return pair;
    }

    public static void UseAccessToken(HttpClient client, string? accessToken)
    {
        client.DefaultRequestHeaders.Remove("Cookie");
        client.DefaultRequestHeaders.Authorization = string.IsNullOrEmpty(accessToken)
            ? null
            : new AuthenticationHeaderValue("Bearer", accessToken);
    }
}

public sealed record CapturedResetEmail(string ToEmail, string ToName, string ResetUrl, int ExpiresInMinutes);

public sealed class FakePasswordResetEmailSender : IPasswordResetEmailSender
{
    private readonly List<CapturedResetEmail> _sent = [];

    public bool IsConfigured { get; set; } = true;
    public bool ThrowOnSend { get; set; }
    public IReadOnlyList<CapturedResetEmail> SentEmails => _sent;

    public void Clear() => _sent.Clear();

    public Task SendPasswordResetEmailAsync(
        string toEmail,
        string toName,
        string resetUrl,
        int expiresInMinutes,
        CancellationToken ct)
    {
        if (ThrowOnSend)
        {
            throw new IOException("Simulated SMTP failure.");
        }

        _sent.Add(new CapturedResetEmail(toEmail, toName, resetUrl, expiresInMinutes));
        return Task.CompletedTask;
    }
}

public sealed class AdjustableTimeProvider(DateTimeOffset? start = null) : TimeProvider
{
    private DateTimeOffset _utcNow = start ?? DateTimeOffset.UtcNow;

    public override DateTimeOffset GetUtcNow() => _utcNow;

    public void Advance(TimeSpan delta) => _utcNow = _utcNow.Add(delta);
}

public sealed class TestWebApplicationFactory : WebApplicationFactory<Program>, IDisposable
{
    public string DatabasePath { get; } =
        Path.Combine(Path.GetTempPath(), $"easyfrete-tests-{Guid.NewGuid():N}.db");

    public FakePasswordResetEmailSender EmailSender { get; } = new();
    public AdjustableTimeProvider Clock { get; } = new();

    public TestWebApplicationFactory()
    {
        Environment.SetEnvironmentVariable("ASPNETCORE_ENVIRONMENT", "Testing");
        Environment.SetEnvironmentVariable("ADMIN_EMAIL", "admin@easyfrete.test");
        Environment.SetEnvironmentVariable("ADMIN_PASSWORD", "AdminTeste123!");
        Environment.SetEnvironmentVariable("JWT_SECRET", "easyfrete-tests-jwt-secret-32-chars-minimum");
        Environment.SetEnvironmentVariable("JWT_ISSUER", "easyfrete-api");
        Environment.SetEnvironmentVariable("JWT_AUDIENCE", "easyfrete-web");
        Environment.SetEnvironmentVariable("EXTERNAL_CALC_API_KEY", "external-test-key");
        Environment.SetEnvironmentVariable("SYNC_API_KEY", "sync-test-key");
        Environment.SetEnvironmentVariable("SQLITE_PATH", DatabasePath);
        Environment.SetEnvironmentVariable("FRONTEND_BASE_URL", "https://easyfrete.test");
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.RemoveAll<AppDbContext>();
            services.RemoveAll<ApiSettings>();
            services.RemoveAll<IPasswordResetEmailSender>();
            services.RemoveAll<TimeProvider>();

            services.AddDbContext<AppDbContext>(options =>
                options.UseSqlite($"Data Source={DatabasePath};Foreign Keys=True"));
            services.AddSingleton(new ApiSettings
            {
                AdminEmail = "admin@easyfrete.test",
                AdminPassword = "AdminTeste123!",
                JwtSecret = "easyfrete-tests-jwt-secret-32-chars-minimum",
                JwtIssuer = "easyfrete-api",
                JwtAudience = "easyfrete-web",
                JwtExpirationMinutes = 15,
                ExternalCalcApiKey = "external-test-key",
                SyncApiKey = "sync-test-key",
                SqlitePath = DatabasePath,
                FrontendBaseUrl = "https://easyfrete.test",
                PasswordResetTokenMinutes = 30,
                PasswordResetMaxAttempts = 2,
                PasswordResetLockoutHours = 24
            });
            services.AddSingleton<IPasswordResetEmailSender>(EmailSender);
            services.AddSingleton<TimeProvider>(Clock);
        });
    }

    public new void Dispose()
    {
        base.Dispose();
        SqliteConnection.ClearAllPools();
        foreach (var path in new[] { DatabasePath, $"{DatabasePath}-wal", $"{DatabasePath}-shm" })
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }
}
