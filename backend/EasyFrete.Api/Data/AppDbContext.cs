using EasyFrete.Api.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace EasyFrete.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<DeletionRequest> DeletionRequests => Set<DeletionRequest>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<PasswordResetToken> PasswordResetTokens => Set<PasswordResetToken>();
    public DbSet<PasswordResetThrottle> PasswordResetThrottles => Set<PasswordResetThrottle>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<MagaluTariff> MagaluTariffs => Set<MagaluTariff>();
    public DbSet<MagaluSettings> MagaluSettings => Set<MagaluSettings>();
    public DbSet<AmazonTariff> AmazonTariffs => Set<AmazonTariff>();
    public DbSet<AmazonSettings> AmazonSettings => Set<AmazonSettings>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }
}

public sealed class AppDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite("Data Source=easyfrete.db;Foreign Keys=True")
            .Options;

        return new AppDbContext(options);
    }
}
