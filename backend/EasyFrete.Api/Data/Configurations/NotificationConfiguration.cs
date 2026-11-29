using EasyFrete.Api.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EasyFrete.Api.Data.Configurations;

public sealed class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        builder.ToTable("Notificacoes");
        builder.HasKey(n => n.Id);
        builder.Property(n => n.Id).ValueGeneratedNever();
        builder.Property(n => n.RecipientId).HasColumnName("DestinatarioId");
        builder.Property(n => n.Type).HasColumnName("Tipo").HasMaxLength(48).IsRequired();
        builder.Property(n => n.Title).HasColumnName("Titulo").HasMaxLength(140).IsRequired();
        builder.Property(n => n.Message).HasColumnName("Mensagem").HasMaxLength(500).IsRequired();
        builder.Property(n => n.ReferenceId).HasColumnName("ReferenciaId");
        builder.Property(n => n.IsRead).HasColumnName("Lida");
        builder.Property(n => n.CreatedAt).HasColumnName("CriadoEm");
        builder.Property(n => n.ReadAt).HasColumnName("LidaEm");

        builder.HasIndex(n => new { n.RecipientId, n.IsRead, n.CreatedAt })
            .HasDatabaseName("IX_Notificacoes_DestinatarioId_Lida_CriadoEm");

        builder.HasOne(n => n.Recipient)
            .WithMany()
            .HasForeignKey(n => n.RecipientId)
            .HasConstraintName("FK_Notificacoes_Usuarios_DestinatarioId")
            .OnDelete(DeleteBehavior.Cascade);
    }
}
