using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EasyFrete.Api.Data;
using EasyFrete.Api.Models.Constants;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace EasyFrete.Api.Tests;

[TestFixture]
public sealed class MasterDeletionAndPasswordResetTests
{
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
    public async Task MasterAccount_IsProtectedAgainstSelfDeleteRoleEmailAndAdminTampering()
    {
        var masterToken = await LoginAsync("admin@easyfrete.test", "AdminTeste123!");
        Guid masterId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var master = db.Users.Single(u => u.Email == "admin@easyfrete.test");
            Assert.That(master.Role, Is.EqualTo(UserRoles.Master));
            Assert.That(master.Status, Is.EqualTo(UserStatuses.Approved));
            masterId = master.Id;
        }

        // Master can edit only its own name
        UseSessionCookie(masterToken);
        var renameSelf = await _client.PatchAsJsonAsync(
            $"/api/v1/admin/usuarios/{masterId}",
            new { nome = "Mayra Master" });
        Assert.That(renameSelf.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Master can never delete itself or change its own email, role, or status
        var selfDelete = await _client.DeleteAsync($"/api/v1/admin/usuarios/{masterId}");
        Assert.That(selfDelete.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        var selfEmail = await _client.PatchAsJsonAsync(
            $"/api/v1/admin/usuarios/{masterId}",
            new { email = "novo@easyfrete.test" });
        Assert.That(selfEmail.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        var selfRole = await _client.PatchAsJsonAsync(
            $"/api/v1/admin/usuarios/{masterId}",
            new { role = UserRoles.Admin });
        Assert.That(selfRole.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        // Create a common Admin
        var adminId = await RegisterAndApproveAsync("Admin Comum", "admin.comum@easyfrete.test", "SenhaForte123!", UserRoles.Admin, masterToken);

        // Nobody can promote another user to Master
        UseSessionCookie(masterToken);
        var promoteToMaster = await _client.PatchAsJsonAsync(
            $"/api/v1/admin/usuarios/{adminId}",
            new { role = UserRoles.Master });
        Assert.That(promoteToMaster.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        // Common Admin cannot edit, delete, or request deletion of Master
        var commonAdminToken = await LoginAsync("admin.comum@easyfrete.test", "SenhaForte123!");
        UseSessionCookie(commonAdminToken);

        var tamperName = await _client.PatchAsJsonAsync(
            $"/api/v1/admin/usuarios/{masterId}",
            new { nome = "Hackeado" });
        Assert.That(tamperName.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

        var deleteMaster = await _client.DeleteAsync($"/api/v1/admin/usuarios/{masterId}");
        Assert.That(deleteMaster.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

        var requestDeleteMaster = await _client.PostAsJsonAsync("/api/v1/admin/exclusoes", new
        {
            usuarioAlvoId = masterId,
            motivo = "Tentativa indevida de excluir a Master"
        });
        Assert.That(requestDeleteMaster.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task CommonAdmin_ManagesOnlyUsers_AndCannotTouchOtherAdminsOrDirectDelete()
    {
        var masterToken = await LoginAsync("admin@easyfrete.test", "AdminTeste123!");
        var admin1Id = await RegisterAndApproveAsync("Admin Um", "admin1@easyfrete.test", "SenhaForte123!", UserRoles.Admin, masterToken);
        var admin2Id = await RegisterAndApproveAsync("Admin Dois", "admin2@easyfrete.test", "SenhaForte123!", UserRoles.Admin, masterToken);
        var userId = await RegisterAndApproveAsync("Usuario Um", "user1@easyfrete.test", "SenhaForte123!", UserRoles.User, masterToken);

        var admin1Token = await LoginAsync("admin1@easyfrete.test", "SenhaForte123!");
        UseSessionCookie(admin1Token);

        // Admin can edit name/email/status of a User
        var editUser = await _client.PatchAsJsonAsync(
            $"/api/v1/admin/usuarios/{userId}",
            new { nome = "Usuario Editado", email = "user1.editado@easyfrete.test" });
        Assert.That(editUser.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Admin cannot promote a User to Admin
        var promoteUser = await _client.PatchAsJsonAsync(
            $"/api/v1/admin/usuarios/{userId}",
            new { role = UserRoles.Admin });
        Assert.That(promoteUser.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

        // Admin cannot edit another Admin or themselves via the admin panel
        var editOtherAdmin = await _client.PatchAsJsonAsync(
            $"/api/v1/admin/usuarios/{admin2Id}",
            new { nome = "Outro Nome" });
        Assert.That(editOtherAdmin.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

        var editSelfAdmin = await _client.PatchAsJsonAsync(
            $"/api/v1/admin/usuarios/{admin1Id}",
            new { nome = "Auto Edit" });
        Assert.That(editSelfAdmin.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

        // Admin cannot directly delete users or request deletion of another Admin
        var directDelete = await _client.DeleteAsync($"/api/v1/admin/usuarios/{userId}");
        Assert.That(directDelete.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

        var reqDeleteOtherAdmin = await _client.PostAsJsonAsync("/api/v1/admin/exclusoes", new
        {
            usuarioAlvoId = admin2Id,
            motivo = "Tentativa de pedir exclusão de outro admin"
        });
        Assert.That(reqDeleteOtherAdmin.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task DeletionRequestFlow_NotifiesMasterAndAdminOnApprovalAndRejection_AndRevokesDeletedJwt()
    {
        var masterToken = await LoginAsync("admin@easyfrete.test", "AdminTeste123!");
        await RegisterAndApproveAsync("Admin Solicitante", "solicitante@easyfrete.test", "SenhaForte123!", UserRoles.Admin, masterToken);

        // New user registers -> creates pending registration notification and does NOT send email
        AuthCookieTestHelper.UseAccessToken(_client, null);
        var reg1 = await _client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            nome = "Alvo Aprovacao",
            email = "alvo1@easyfrete.test",
            password = "SenhaForte123!"
        });
        Assert.That(reg1.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        Assert.That(_factory.EmailSender.SentEmails, Is.Empty);

        // Master sees pending registration notification
        UseSessionCookie(masterToken);
        var masterNotifsRes = await _client.GetAsync("/api/v1/admin/notificacoes");
        Assert.That(masterNotifsRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using (var notifJson = JsonDocument.Parse(await masterNotifsRes.Content.ReadAsStringAsync()))
        {
            Assert.That(notifJson.RootElement.GetProperty("naoLidas").GetInt32(), Is.GreaterThanOrEqualTo(1));
            Assert.That(
                notifJson.RootElement.GetProperty("itens").EnumerateArray()
                    .Any(n => n.GetProperty("tipo").GetString() == NotificationTypes.PendingRegistration),
                Is.True);
        }

        // Approve target1 and target2
        Guid target1Id;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            target1Id = db.Users.Single(u => u.Email == "alvo1@easyfrete.test").Id;
        }
        await _client.PatchAsJsonAsync($"/api/v1/admin/usuarios/{target1Id}", new { status = UserStatuses.Approved });
        var target2Id = await RegisterAndApproveAsync("Alvo Recusa", "alvo2@easyfrete.test", "SenhaForte123!", UserRoles.User, masterToken);

        // target1 logs in (gets valid JWT before deletion)
        var target1Token = await LoginAsync("alvo1@easyfrete.test", "SenhaForte123!");

        // Admin requests deletion of target1 and target2
        var adminToken = await LoginAsync("solicitante@easyfrete.test", "SenhaForte123!");
        UseSessionCookie(adminToken);

        var req1Res = await _client.PostAsJsonAsync("/api/v1/admin/exclusoes", new
        {
            usuarioAlvoId = target1Id,
            motivo = "Colaborador desligado da operação."
        });
        Assert.That(req1Res.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        Guid req1Id;
        using (var json = JsonDocument.Parse(await req1Res.Content.ReadAsStringAsync()))
        {
            req1Id = json.RootElement.GetProperty("id").GetGuid();
        }

        // Duplicate request for the same user returns 409 Conflict
        var dupReq = await _client.PostAsJsonAsync("/api/v1/admin/exclusoes", new
        {
            usuarioAlvoId = target1Id,
            motivo = "Outro motivo duplicado."
        });
        Assert.That(dupReq.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));

        var req2Res = await _client.PostAsJsonAsync("/api/v1/admin/exclusoes", new
        {
            usuarioAlvoId = target2Id,
            motivo = "Revisar necessidade de acesso."
        });
        Assert.That(req2Res.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        Guid req2Id;
        using (var json = JsonDocument.Parse(await req2Res.Content.ReadAsStringAsync()))
        {
            req2Id = json.RootElement.GetProperty("id").GetGuid();
        }

        // Master receives deletion request notifications, approves req1, and rejects req2
        UseSessionCookie(masterToken);
        var masterNotifs2 = await _client.GetAsync("/api/v1/admin/notificacoes");
        using (var json = JsonDocument.Parse(await masterNotifs2.Content.ReadAsStringAsync()))
        {
            Assert.That(
                json.RootElement.GetProperty("itens").EnumerateArray()
                    .Count(n => n.GetProperty("tipo").GetString() == NotificationTypes.DeletionRequest && !n.GetProperty("lida").GetBoolean()),
                Is.EqualTo(2));
        }

        var approveRes = await _client.PostAsJsonAsync($"/api/v1/admin/exclusoes/{req1Id}/aprovar", new { });
        Assert.That(approveRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var rejectRes = await _client.PostAsJsonAsync($"/api/v1/admin/exclusoes/{req2Id}/recusar", new
        {
            observacao = "Ainda utiliza o sistema para conferência mensal."
        });
        Assert.That(rejectRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // target1 was deleted and its old JWT is revoked immediately (401)
        UseSessionCookie(target1Token);
        var revokedCall = await _client.GetAsync("/api/v1/produtos");
        Assert.That(revokedCall.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        // Requesting Admin receives Approved/Rejected notifications and sees full history
        UseSessionCookie(adminToken);
        var adminHistory = await _client.GetAsync("/api/v1/admin/exclusoes");
        Assert.That(adminHistory.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using (var histJson = JsonDocument.Parse(await adminHistory.Content.ReadAsStringAsync()))
        {
            var items = histJson.RootElement.EnumerateArray().ToList();
            Assert.That(items.Count, Is.EqualTo(2));
            Assert.That(items.Any(i => i.GetProperty("status").GetString() == DeletionRequestStatuses.Approved), Is.True);
            Assert.That(items.Any(i =>
                i.GetProperty("status").GetString() == DeletionRequestStatuses.Rejected &&
                i.GetProperty("observacaoDecisao").GetString() == "Ainda utiliza o sistema para conferência mensal."), Is.True);
        }

        var adminNotifs = await _client.GetAsync("/api/v1/admin/notificacoes");
        using (var notifJson = JsonDocument.Parse(await adminNotifs.Content.ReadAsStringAsync()))
        {
            var types = notifJson.RootElement.GetProperty("itens").EnumerateArray()
                .Select(n => n.GetProperty("tipo").GetString())
                .ToList();
            Assert.That(types, Does.Contain(NotificationTypes.DeletionApproved));
            Assert.That(types, Does.Contain(NotificationTypes.DeletionRejected));
        }

        // Mark all as read resets unread counter to 0
        var markAll = await _client.PostAsync("/api/v1/admin/notificacoes/marcar-todas-lidas", null);
        Assert.That(markAll.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var adminNotifsAfter = await _client.GetAsync("/api/v1/admin/notificacoes");
        using (var afterJson = JsonDocument.Parse(await adminNotifsAfter.Content.ReadAsStringAsync()))
        {
            Assert.That(afterJson.RootElement.GetProperty("naoLidas").GetInt32(), Is.EqualTo(0));
        }
    }

    [Test]
    public async Task PasswordReset_EnforcesTwoSendsAnd24hLockout_HashesTokens_AndRevokesOldSessions()
    {
        var masterToken = await LoginAsync("admin@easyfrete.test", "AdminTeste123!");
        await RegisterAndApproveAsync("Usuario Reset", "reset@easyfrete.test", "SenhaAntiga123!", UserRoles.User, masterToken);

        // Login before reset to verify the old session is revoked after password reset
        var oldJwt = await LoginAsync("reset@easyfrete.test", "SenhaAntiga123!");
        AuthCookieTestHelper.UseAccessToken(_client, null);

        // 1st send -> OK + email sent
        var first = await _client.PostAsJsonAsync("/api/v1/auth/forgot-password", new { email = "reset@easyfrete.test" });
        Assert.That(first.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(_factory.EmailSender.SentEmails.Count, Is.EqualTo(1));
        var token1 = ExtractTokenFromUrl(_factory.EmailSender.SentEmails[0].ResetUrl);

        // Plaintext token NEVER exists in the database (only SHA-256 hex hash)
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var saved = await db.PasswordResetTokens.SingleAsync();
            Assert.That(saved.TokenHash, Is.Not.EqualTo(token1));
            Assert.That(saved.TokenHash.Length, Is.EqualTo(64));
        }

        // 2nd send -> OK + 2nd email sent (and 1st token automatically revoked)
        var second = await _client.PostAsJsonAsync("/api/v1/auth/forgot-password", new { email = "reset@easyfrete.test" });
        Assert.That(second.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(_factory.EmailSender.SentEmails.Count, Is.EqualTo(2));
        var token2 = ExtractTokenFromUrl(_factory.EmailSender.SentEmails[1].ResetUrl);

        var validateOld = await _client.GetAsync($"/api/v1/auth/reset-password/validate?token={Uri.EscapeDataString(token1)}");
        Assert.That(validateOld.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        var validateCurrent = await _client.GetAsync($"/api/v1/auth/reset-password/validate?token={Uri.EscapeDataString(token2)}");
        Assert.That(validateCurrent.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // 3rd send within 24h -> BLOCKED (429 TooManyRequests), no extra email sent
        var third = await _client.PostAsJsonAsync("/api/v1/auth/forgot-password", new { email = "reset@easyfrete.test" });
        Assert.That(third.StatusCode, Is.EqualTo(HttpStatusCode.TooManyRequests));
        Assert.That(_factory.EmailSender.SentEmails.Count, Is.EqualTo(2));

        // Reset password with token2
        var resetRes = await _client.PostAsJsonAsync("/api/v1/auth/reset-password", new
        {
            token = token2,
            newPassword = "NovaSenhaSegura456!"
        });
        Assert.That(resetRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Reusing the same token fails (single-use)
        var reuseRes = await _client.PostAsJsonAsync("/api/v1/auth/reset-password", new
        {
            token = token2,
            newPassword = "OutraSenhaSegura789!"
        });
        Assert.That(reuseRes.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        // Old JWT (from before reset) was immediately revoked via SecurityStamp
        UseSessionCookie(oldJwt);
        var callWithOldJwt = await _client.GetAsync("/api/v1/produtos");
        Assert.That(callWithOldJwt.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        AuthCookieTestHelper.UseAccessToken(_client, null);

        // Every Refresh Token (session) of the user was revoked by the password reset
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var resetUserId = await db.Users.Where(u => u.Email == "reset@easyfrete.test").Select(u => u.Id).SingleAsync();
            Assert.That(await db.RefreshTokens.CountAsync(t => t.UserId == resetUserId), Is.GreaterThan(0));
            Assert.That(await db.RefreshTokens.AnyAsync(t => t.UserId == resetUserId && t.RevokedAt == null), Is.False);
        }

        // Old password no longer works; new password logs in normally
        var oldLogin = await _client.PostAsJsonAsync("/api/v1/auth/login", new
        {
            email = "reset@easyfrete.test",
            password = "SenhaAntiga123!"
        });
        Assert.That(oldLogin.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        var newToken = await LoginAsync("reset@easyfrete.test", "NovaSenhaSegura456!");
        Assert.That(newToken, Is.Not.Empty);

        // After 24h + 1 min, the lockout expires and allows sending again
        _factory.Clock.Advance(TimeSpan.FromHours(24).Add(TimeSpan.FromMinutes(1)));
        var after24h = await _client.PostAsJsonAsync("/api/v1/auth/forgot-password", new { email = "reset@easyfrete.test" });
        Assert.That(after24h.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(_factory.EmailSender.SentEmails.Count, Is.EqualTo(3));

        // Token expires after 30 minutes
        var token3 = ExtractTokenFromUrl(_factory.EmailSender.SentEmails[2].ResetUrl);
        _factory.Clock.Advance(TimeSpan.FromMinutes(31));
        var expiredValidate = await _client.GetAsync($"/api/v1/auth/reset-password/validate?token={Uri.EscapeDataString(token3)}");
        Assert.That(expiredValidate.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task PasswordReset_PreventsAccountEnumeration_ProtectsMaster_AndHandlesUnconfiguredSmtp()
    {
        // Non-existent email returns generic 200, sends no email, and still enforces 2x/24h lockout
        var u1 = await _client.PostAsJsonAsync("/api/v1/auth/forgot-password", new { email = "fantasma@easyfrete.test" });
        var u2 = await _client.PostAsJsonAsync("/api/v1/auth/forgot-password", new { email = "fantasma@easyfrete.test" });
        var u3 = await _client.PostAsJsonAsync("/api/v1/auth/forgot-password", new { email = "fantasma@easyfrete.test" });
        Assert.That(u1.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(u2.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(u3.StatusCode, Is.EqualTo(HttpStatusCode.TooManyRequests));
        Assert.That(_factory.EmailSender.SentEmails, Is.Empty);

        // Master account does not trigger reset email (managed via .env), preserving generic response
        var masterReset = await _client.PostAsJsonAsync("/api/v1/auth/forgot-password", new { email = "admin@easyfrete.test" });
        Assert.That(masterReset.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(_factory.EmailSender.SentEmails, Is.Empty);

        // If SMTP is unconfigured, returns 503 without consuming an attempt
        _factory.EmailSender.IsConfigured = false;
        var noSmtp = await _client.PostAsJsonAsync("/api/v1/auth/forgot-password", new { email = "outro@easyfrete.test" });
        Assert.That(noSmtp.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
    }

    private void UseSessionCookie(string cookiePair)
    {
        AuthCookieTestHelper.UseAccessToken(_client, cookiePair);
    }

    private async Task<string> LoginAsync(string email, string password)
    {
        AuthCookieTestHelper.UseAccessToken(_client, null);
        var res = await _client.PostAsJsonAsync("/api/v1/auth/login", new { email, password });
        Assert.That(res.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var json = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
        Assert.That(json.RootElement.TryGetProperty("token", out _), Is.False);
        return await AuthCookieTestHelper.ExtractAccessTokenAsync(res);
    }

    private async Task<Guid> RegisterAndApproveAsync(
        string name,
        string email,
        string password,
        string role,
        string masterToken)
    {
        _client.DefaultRequestHeaders.Authorization = null;
        var reg = await _client.PostAsJsonAsync("/api/v1/auth/register", new { nome = name, email, password });
        Assert.That(reg.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        Guid id;
        using (var json = JsonDocument.Parse(await reg.Content.ReadAsStringAsync()))
        {
            id = json.RootElement.GetProperty("id").GetGuid();
        }

        UseSessionCookie(masterToken);
        var patch = await _client.PatchAsJsonAsync($"/api/v1/admin/usuarios/{id}", new
        {
            status = UserStatuses.Approved,
            role
        });
        Assert.That(patch.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        return id;
    }

    private static string ExtractTokenFromUrl(string url)
    {
        var uri = new Uri(url);
        var query = uri.Query.TrimStart('?');
        foreach (var pair in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = pair.Split('=', 2);
            if (kv.Length == 2 && kv[0] == "reset")
                return Uri.UnescapeDataString(kv[1]);
        }
        throw new InvalidOperationException($"Token 'reset' not found in URL: {url}");
    }
}
