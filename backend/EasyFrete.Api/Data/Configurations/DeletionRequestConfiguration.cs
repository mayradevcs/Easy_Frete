using EasyFrete.Api.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EasyFrete.Api.Data.Configurations;

public sealed class DeletionRequestConfiguration : IEntityTypeConfiguration<DeletionRequest>
{
    public void Configure(EntityTypeBuilder<DeletionRequest> builder)
    {
        builder.ToTable("SolicitacoesExclusao");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.TargetUserId).HasColumnName("UsuarioAlvoId");
        builder.Property(s => s.TargetUserName).HasColumnName("UsuarioAlvoNome").HasMaxLength(120).IsRequired();
        builder.Property(s => s.TargetUserEmail).HasColumnName("UsuarioAlvoEmail").HasMaxLength(180).IsRequired();
        builder.Property(s => s.RequestedById).HasColumnName("SolicitadoPorId");
        builder.Property(s => s.RequestedByName).HasColumnName("SolicitadoPorNome").HasMaxLength(120).IsRequired();
        builder.Property(s => s.Reason).HasColumnName("Motivo").HasMaxLength(500).IsRequired();
        builder.Property(s => s.Status).HasMaxLength(32).IsRequired();
        builder.Property(s => s.CreatedAt).HasColumnName("CriadoEm");
        builder.Property(s => s.DecidedById).HasColumnName("DecididoPorId");
        builder.Property(s => s.DecidedByName).HasColumnName("DecididoPorNome").HasMaxLength(120);
        builder.Property(s => s.DecisionNotes).HasColumnName("ObservacaoDecisao").HasMaxLength(500);
        builder.Property(s => s.DecidedAt).HasColumnName("DecididoEm");

        builder.HasIndex(s => new { s.TargetUserId, s.Status })
            .HasDatabaseName("IX_SolicitacoesExclusao_UsuarioAlvoId_Status");
        builder.HasIndex(s => new { s.RequestedById, s.CreatedAt })
            .HasDatabaseName("IX_SolicitacoesExclusao_SolicitadoPorId_CriadoEm");
    }
}
