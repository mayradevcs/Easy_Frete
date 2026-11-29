using EasyFrete.Api.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EasyFrete.Api.Data.Configurations;

public sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.ToTable("Produtos");
        builder.HasKey(p => p.Sku);
        builder.Property(p => p.Sku).HasMaxLength(64).UseCollation("NOCASE");
        builder.Property(p => p.Name).HasColumnName("Nome").HasMaxLength(255).IsRequired();
        builder.Property(p => p.RealWeightKg).HasColumnName("PesoRealKg");
        builder.Property(p => p.LengthCm).HasColumnName("ComprimentoCm");
        builder.Property(p => p.WidthCm).HasColumnName("LarguraCm");
        builder.Property(p => p.HeightCm).HasColumnName("AlturaCm");
        builder.Property(p => p.UpdatedAt).HasColumnName("AtualizadoEm");
        builder.Property(p => p.DriveLink).HasColumnName("LinkDrive");
    }
}
