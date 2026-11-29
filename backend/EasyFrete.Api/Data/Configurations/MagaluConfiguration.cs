using EasyFrete.Api.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EasyFrete.Api.Data.Configurations;

public sealed class MagaluTariffConfiguration : IEntityTypeConfiguration<MagaluTariff>
{
    public void Configure(EntityTypeBuilder<MagaluTariff> builder)
    {
        builder.ToTable("TarifasMagalu");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.Property(t => t.RangeDescription).HasColumnName("DescricaoFaixa").HasMaxLength(100).IsRequired();
        builder.Property(t => t.MinWeightKg).HasColumnName("PesoMinKg");
        builder.Property(t => t.MaxWeightKg).HasColumnName("PesoMaxKg");
        builder.Property(t => t.MidTierNoDiscount).HasColumnName("De79a199SemDesconto");
        builder.Property(t => t.MidTierWithDiscount97).HasColumnName("De79a199ComDesconto97");
        builder.Property(t => t.MidTierFulfillment).HasColumnName("De79a199Fulfillment");
        builder.Property(t => t.UpperTierNoDiscount).HasColumnName("Acima199SemDesconto");
        builder.Property(t => t.UpperTierWithDiscount97).HasColumnName("Acima199ComDesconto97");
        builder.Property(t => t.UpperTierFulfillment).HasColumnName("Acima199Fulfillment");
    }
}

public sealed class MagaluSettingsConfiguration : IEntityTypeConfiguration<MagaluSettings>
{
    public void Configure(EntityTypeBuilder<MagaluSettings> builder)
    {
        builder.ToTable("ConfiguracoesMagalu");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.MandatoryFixedFee).HasColumnName("TaxaFixaObrigatoria");
        builder.Property(c => c.TableThreshold).HasColumnName("LimiteTabela");
        builder.Property(c => c.UpperTierThreshold).HasColumnName("LimiteAcima199");
        builder.Property(c => c.BelowThresholdFulfillmentPercent).HasColumnName("PercentualAbaixoLimiteFulfillment");
        builder.Property(c => c.BelowThresholdCollectionPercent).HasColumnName("PercentualAbaixoLimiteColeta");
        builder.Property(c => c.CubicWeightDivisor).HasColumnName("DivisorCubagem");
        builder.Property(c => c.MinimumReputationPercent).HasColumnName("PercentualReputacaoMinima");
        builder.Property(c => c.UpdatedAt).HasColumnName("AtualizadoEm");
    }
}
