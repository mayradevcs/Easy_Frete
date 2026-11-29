using EasyFrete.Api.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EasyFrete.Api.Data.Configurations;

public sealed class AmazonTariffConfiguration : IEntityTypeConfiguration<AmazonTariff>
{
    public void Configure(EntityTypeBuilder<AmazonTariff> builder)
    {
        builder.ToTable("TarifasAmazon");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.Property(t => t.Modality).HasColumnName("Modalidade").HasMaxLength(16).IsRequired();
        builder.Property(t => t.RuleType).HasColumnName("TipoRegra").HasMaxLength(24).IsRequired();
        builder.Property(t => t.WeightRangeDescription).HasColumnName("DescricaoFaixaPeso").HasMaxLength(100).IsRequired();
        builder.Property(t => t.MinPrice).HasColumnName("PrecoMin").HasPrecision(10, 2);
        builder.Property(t => t.MaxPrice).HasColumnName("PrecoMax").HasPrecision(10, 2);
        builder.Property(t => t.MinWeightKg).HasColumnName("PesoMinKg").HasPrecision(10, 3);
        builder.Property(t => t.MaxWeightKg).HasColumnName("PesoMaxKg").HasPrecision(10, 3);
        builder.Property(t => t.TariffAmount).HasColumnName("Tarifa").HasPrecision(10, 2);
        builder.Property(t => t.CustomerShipping).HasColumnName("FreteCliente").HasMaxLength(32).IsRequired();

        builder.HasIndex(t => new { t.Modality, t.RuleType, t.MinPrice, t.MaxPrice, t.MaxWeightKg })
            .HasDatabaseName("IX_TarifasAmazon_Modalidade_TipoRegra_PrecoMin_PrecoMax_PesoMaxKg");
    }
}

public sealed class AmazonSettingsConfiguration : IEntityTypeConfiguration<AmazonSettings>
{
    public void Configure(EntityTypeBuilder<AmazonSettings> builder)
    {
        builder.ToTable("ConfiguracoesAmazon");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.UsesCubicWeight).HasColumnName("UsaPesoCubado");
        builder.Property(c => c.WeightTablePriceThreshold).HasColumnName("LimitePrecoTabelaPeso").HasPrecision(10, 2);
        builder.Property(c => c.WeightTableMaxKg).HasColumnName("LimitePesoTabelaKg").HasPrecision(10, 3);
        builder.Property(c => c.DbaReferenceRegion).HasColumnName("RegiaoReferenciaDba").HasMaxLength(64).IsRequired();
        builder.Property(c => c.MandatoryFixedFee).HasColumnName("TaxaFixaObrigatoria").HasPrecision(10, 2);
        builder.Property(c => c.UpdatedAt).HasColumnName("AtualizadoEm");
    }
}
