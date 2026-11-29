using EasyFrete.Api.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EasyFrete.Api.Data.Configurations;

public sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        builder.ToTable("TokensAtualizacao");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.Property(t => t.UserId).HasColumnName("UsuarioId");
        builder.Property(t => t.TokenHash).HasMaxLength(64).IsRequired();
        builder.Property(t => t.FamilyId).HasColumnName("FamiliaId");
        builder.Property(t => t.CreatedAt).HasColumnName("CriadoEm");
        builder.Property(t => t.ExpiresAt).HasColumnName("ExpiraEm");
        builder.Property(t => t.RevokedAt).HasColumnName("RevogadoEm");

        builder.HasIndex(t => t.TokenHash)
            .HasDatabaseName("IX_TokensAtualizacao_TokenHash")
            .IsUnique();
        builder.HasIndex(t => t.FamilyId)
            .HasDatabaseName("IX_TokensAtualizacao_FamiliaId");
        builder.HasIndex(t => t.UserId)
            .HasDatabaseName("IX_TokensAtualizacao_UsuarioId");

        builder.HasOne(t => t.User)
            .WithMany()
            .HasForeignKey(t => t.UserId)
            .HasConstraintName("FK_TokensAtualizacao_Usuarios_UsuarioId")
            .OnDelete(DeleteBehavior.Cascade);
    }
}
