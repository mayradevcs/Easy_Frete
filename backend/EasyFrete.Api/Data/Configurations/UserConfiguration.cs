using EasyFrete.Api.Models.Constants;
using EasyFrete.Api.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EasyFrete.Api.Data.Configurations;

public sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("Usuarios");
        builder.HasKey(u => u.Id);
        builder.Property(u => u.Id).ValueGeneratedNever();
        builder.Property(u => u.Name).HasColumnName("Nome").HasMaxLength(120).IsRequired();
        builder.Property(u => u.Email).HasMaxLength(180).IsRequired().UseCollation("NOCASE");
        builder.HasIndex(u => u.Email).HasDatabaseName("IX_Usuarios_Email").IsUnique();
        builder.Property(u => u.PasswordHash).IsRequired();
        builder.Property(u => u.Role).HasMaxLength(32).IsRequired();
        builder.Property(u => u.Status).HasMaxLength(32).IsRequired();
        builder.Property(u => u.SecurityStamp)
            .HasMaxLength(64)
            .IsRequired()
            .HasDefaultValue(AuthConstants.LegacySecurityStamp);
        builder.Property(u => u.CreatedAt).HasColumnName("CriadoEm");
        builder.Property(u => u.UpdatedAt).HasColumnName("AtualizadoEm");
    }
}
