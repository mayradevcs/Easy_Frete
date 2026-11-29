using EasyFrete.Api.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EasyFrete.Api.Data.Configurations;

public sealed class PasswordResetTokenConfiguration : IEntityTypeConfiguration<PasswordResetToken>
{
    public void Configure(EntityTypeBuilder<PasswordResetToken> builder)
    {
        builder.ToTable("TokensRedefinicaoSenha");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.Property(t => t.UserId).HasColumnName("UsuarioId");
        builder.Property(t => t.TokenHash).HasMaxLength(64).IsRequired();
        builder.Property(t => t.CreatedAt).HasColumnName("CriadoEm");
        builder.Property(t => t.ExpiresAt).HasColumnName("ExpiraEm");
        builder.Property(t => t.UsedAt).HasColumnName("UsadoEm");
        builder.Property(t => t.RevokedAt).HasColumnName("RevogadoEm");

        builder.HasIndex(t => t.TokenHash)
            .HasDatabaseName("IX_TokensRedefinicaoSenha_TokenHash")
            .IsUnique();
        builder.HasIndex(t => new { t.UserId, t.CreatedAt })
            .HasDatabaseName("IX_TokensRedefinicaoSenha_UsuarioId_CriadoEm");

        builder.HasOne(t => t.User)
            .WithMany()
            .HasForeignKey(t => t.UserId)
            .HasConstraintName("FK_TokensRedefinicaoSenha_Usuarios_UsuarioId")
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class PasswordResetThrottleConfiguration : IEntityTypeConfiguration<PasswordResetThrottle>
{
    public void Configure(EntityTypeBuilder<PasswordResetThrottle> builder)
    {
        builder.ToTable("ControlesEnvioRedefinicao");
        builder.HasKey(c => c.EmailHash);
        builder.Property(c => c.EmailHash).HasMaxLength(64).IsRequired();
        builder.Property(c => c.AttemptsInWindow).HasColumnName("TentativasNaJanela");
        builder.Property(c => c.FirstAttemptAt).HasColumnName("PrimeiraTentativaEm");
        builder.Property(c => c.LastAttemptAt).HasColumnName("UltimaTentativaEm");
        builder.Property(c => c.LockedUntil).HasColumnName("BloqueadoAteEm");
    }
}
