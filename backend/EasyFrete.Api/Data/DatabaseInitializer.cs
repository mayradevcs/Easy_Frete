using EasyFrete.Api.Configuration;
using EasyFrete.Api.Models.Constants;
using EasyFrete.Api.Models.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace EasyFrete.Api.Data;

public static class DatabaseInitializer
{
    /// <summary>
    /// Applies pending EF Core migrations, seeds or reconciles the Master account from environment settings,
    /// ensures all users have a valid SecurityStamp, and enables SQLite WAL mode.
    /// </summary>
    public static async Task InitializeDatabaseAsync(this WebApplication app)
    {
        var settings = app.Services.GetRequiredService<ApiSettings>();
        var clock = app.Services.GetRequiredService<TimeProvider>();

        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        if (!db.Database.GetMigrations().Any())
        {
            throw new InvalidOperationException(
                "No migrations found. Run 'dotnet ef migrations add InitialCreate -o Data/Migrations' " +
                "in backend/EasyFrete.Api and commit Data/Migrations.");
        }

        await db.Database.MigrateAsync();

        var now = clock.GetUtcNow().UtcDateTime;
        var masterEmail = settings.NormalizedAdminEmail;
        var passwordHasher = new PasswordHasher<User>();

        // Ensure only the account configured via ADMIN_EMAIL holds the Master role
        var previousMasters = await db.Users
            .Where(u => u.Role == UserRoles.Master && u.Email != masterEmail)
            .ToListAsync();
        foreach (var previousMaster in previousMasters)
        {
            previousMaster.Role = UserRoles.Admin;
            previousMaster.SecurityStamp = Guid.NewGuid().ToString("N");
            previousMaster.UpdatedAt = now;
        }

        var master = await db.Users.FirstOrDefaultAsync(u => u.Email == masterEmail);
        if (master is null)
        {
            master = new User
            {
                Name = "Administrador",
                Email = masterEmail,
                Role = UserRoles.Master,
                Status = UserStatuses.Approved,
                SecurityStamp = Guid.NewGuid().ToString("N"),
                CreatedAt = now
            };
            master.PasswordHash = passwordHasher.HashPassword(master, settings.AdminPassword);
            db.Users.Add(master);
        }
        else
        {
            var verification = passwordHasher.VerifyHashedPassword(
                master, master.PasswordHash, settings.AdminPassword);
            var passwordChanged = verification != PasswordVerificationResult.Success &&
                                  verification != PasswordVerificationResult.SuccessRehashNeeded;

            if (passwordChanged)
            {
                master.PasswordHash = passwordHasher.HashPassword(master, settings.AdminPassword);
                master.SecurityStamp = Guid.NewGuid().ToString("N");
                master.UpdatedAt = now;
            }

            if (master.Role != UserRoles.Master || master.Status != UserStatuses.Approved)
            {
                master.Role = UserRoles.Master;
                master.Status = UserStatuses.Approved;
                master.SecurityStamp = Guid.NewGuid().ToString("N");
                master.UpdatedAt = now;
            }

            if (string.IsNullOrWhiteSpace(master.SecurityStamp) ||
                master.SecurityStamp == AuthConstants.LegacySecurityStamp)
            {
                master.SecurityStamp = Guid.NewGuid().ToString("N");
            }
        }

        // Ensure a unique SecurityStamp for migrated existing accounts
        var usersWithoutStamp = await db.Users
            .Where(u => u.SecurityStamp == string.Empty || u.SecurityStamp == AuthConstants.LegacySecurityStamp)
            .ToListAsync();
        foreach (var user in usersWithoutStamp)
        {
            user.SecurityStamp = Guid.NewGuid().ToString("N");
        }

        await db.SaveChangesAsync();
        await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;");
    }
}
