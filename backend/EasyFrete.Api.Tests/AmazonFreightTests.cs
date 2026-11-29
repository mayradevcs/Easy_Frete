using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EasyFrete.Api.Data;
using EasyFrete.Api.DTOs.Freight;
using EasyFrete.Api.Models.Constants;
using EasyFrete.Api.Models.Entities;
using EasyFrete.Api.Services.Freight;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;

namespace EasyFrete.Api.Tests;

[TestFixture]
public sealed class AmazonFreightServiceUnitTests
{
    private SqliteConnection _connection = null!;
    private AppDbContext _db = null!;
    private AmazonFreightService _service = null!;

    [SetUp]
    public async Task SetUp()
    {
        _connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        await _connection.OpenAsync();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        _db = new AppDbContext(options);
        await _db.Database.MigrateAsync();

        SeedDefaultAmazonData(_db);
        await _db.SaveChangesAsync();

        _service = new AmazonFreightService(_db);
    }

    [TearDown]
    public async Task TearDown()
    {
        await _db.DisposeAsync();
        await _connection.DisposeAsync();
    }

    [Test]
    public async Task Price1899Vs1900_Dba_SwitchesFromPaidByCustomerToFree()
    {
        var result1899 = await _service.CalculateAsync(new CalculateAmazonFreightRequest
        {
            ProductPrice = 18.99m,
            RealWeightKg = 0m,
            Modality = AmazonModalities.Dba
        });

        Assert.That(result1899.Success, Is.True);
        Assert.That(result1899.Data!.RuleType, Is.EqualTo(AmazonRuleTypes.Fixed));
        Assert.That(result1899.Data.CustomerShipping, Is.EqualTo(AmazonCustomerShippingTypes.PaidByCustomer));
        Assert.That(result1899.Data.BaseTariff, Is.EqualTo(4.50m));
        Assert.That(result1899.Data.MandatoryFixedFee, Is.EqualTo(0.00m));
        Assert.That(result1899.Data.FinalFreightAmount, Is.EqualTo(4.50m));

        var result1900 = await _service.CalculateAsync(new CalculateAmazonFreightRequest
        {
            ProductPrice = 19.00m,
            RealWeightKg = 0m,
            Modality = AmazonModalities.Dba
        });

        Assert.That(result1900.Success, Is.True);
        Assert.That(result1900.Data!.RuleType, Is.EqualTo(AmazonRuleTypes.Fixed));
        Assert.That(result1900.Data.CustomerShipping, Is.EqualTo(AmazonCustomerShippingTypes.Free));
        Assert.That(result1900.Data.BaseTariff, Is.EqualTo(8.50m));
        Assert.That(result1900.Data.FinalFreightAmount, Is.EqualTo(8.50m));
    }

    [Test]
    public async Task Price2999Vs3000_DbaAndFba_AppliesCorrectFixedBand()
    {
        var dba2999 = await _service.CalculateAsync(new CalculateAmazonFreightRequest
        {
            ProductPrice = 29.99m,
            RealWeightKg = 0.5m,
            Modality = AmazonModalities.Dba
        });
        var dba3000 = await _service.CalculateAsync(new CalculateAmazonFreightRequest
        {
            ProductPrice = 30.00m,
            RealWeightKg = 0.5m,
            Modality = AmazonModalities.Dba
        });

        Assert.That(dba2999.Success, Is.True);
        Assert.That(dba2999.Data!.FinalFreightAmount, Is.EqualTo(8.50m));
        Assert.That(dba3000.Success, Is.True);
        Assert.That(dba3000.Data!.FinalFreightAmount, Is.EqualTo(11.95m));

        var fba2999 = await _service.CalculateAsync(new CalculateAmazonFreightRequest
        {
            ProductPrice = 29.99m,
            RealWeightKg = 0.5m,
            Modality = AmazonModalities.Fba
        });
        var fba3000 = await _service.CalculateAsync(new CalculateAmazonFreightRequest
        {
            ProductPrice = 30.00m,
            RealWeightKg = 0.5m,
            Modality = AmazonModalities.Fba
        });

        Assert.That(fba2999.Success, Is.True);
        Assert.That(fba2999.Data!.RuleType, Is.EqualTo(AmazonRuleTypes.Fixed));
        Assert.That(fba2999.Data.FinalFreightAmount, Is.EqualTo(6.50m));

        Assert.That(fba3000.Success, Is.True);
        Assert.That(fba3000.Data!.RuleType, Is.EqualTo(AmazonRuleTypes.Fixed));
        Assert.That(fba3000.Data.FinalFreightAmount, Is.EqualTo(9.75m));
    }

    [Test]
    public async Task Price7899Vs7900_TransitionsFromFixedToWeightRange()
    {
        var dba7899 = await _service.CalculateAsync(new CalculateAmazonFreightRequest
        {
            ProductPrice = 78.99m,
            RealWeightKg = 0.25m,
            Modality = AmazonModalities.Dba
        });
        var dba7900 = await _service.CalculateAsync(new CalculateAmazonFreightRequest
        {
            ProductPrice = 79.00m,
            RealWeightKg = 0.25m,
            Modality = AmazonModalities.Dba
        });

        Assert.That(dba7899.Success, Is.True);
        Assert.That(dba7899.Data!.RuleType, Is.EqualTo(AmazonRuleTypes.Fixed));
        Assert.That(dba7899.Data.FinalFreightAmount, Is.EqualTo(11.95m));

        Assert.That(dba7900.Success, Is.True);
        Assert.That(dba7900.Data!.RuleType, Is.EqualTo(AmazonRuleTypes.WeightRange));
        Assert.That(dba7900.Data.WeightRangeDescription, Is.EqualTo("0-250g"));
        Assert.That(dba7900.Data.FinalFreightAmount, Is.EqualTo(19.45m));

        var fba7899 = await _service.CalculateAsync(new CalculateAmazonFreightRequest
        {
            ProductPrice = 78.99m,
            RealWeightKg = 0.10m,
            Modality = AmazonModalities.Fba
        });
        var fba7900 = await _service.CalculateAsync(new CalculateAmazonFreightRequest
        {
            ProductPrice = 79.00m,
            RealWeightKg = 0.10m,
            Modality = AmazonModalities.Fba
        });

        Assert.That(fba7899.Success, Is.True);
        Assert.That(fba7899.Data!.RuleType, Is.EqualTo(AmazonRuleTypes.Fixed));
        Assert.That(fba7899.Data.FinalFreightAmount, Is.EqualTo(9.75m));

        Assert.That(fba7900.Success, Is.True);
        Assert.That(fba7900.Data!.RuleType, Is.EqualTo(AmazonRuleTypes.WeightRange));
        Assert.That(fba7900.Data.WeightRangeDescription, Is.EqualTo("0 a 100g"));
        Assert.That(fba7900.Data.FinalFreightAmount, Is.EqualTo(14.20m));
    }

    [Test]
    public async Task ExactBoundaryWeight_Fba010KgAndDba025Kg_DoesNotSkipToNextBand()
    {
        var fba010 = await _service.CalculateAsync(new CalculateAmazonFreightRequest
        {
            ProductPrice = 120.00m,
            RealWeightKg = 0.10m,
            Modality = AmazonModalities.Fba
        });
        Assert.That(fba010.Success, Is.True);
        Assert.That(fba010.Data!.WeightRangeDescription, Is.EqualTo("0 a 100g"));
        Assert.That(fba010.Data.FinalFreightAmount, Is.EqualTo(14.20m));

        var fba0101 = await _service.CalculateAsync(new CalculateAmazonFreightRequest
        {
            ProductPrice = 120.00m,
            RealWeightKg = 0.101m,
            Modality = AmazonModalities.Fba
        });
        Assert.That(fba0101.Success, Is.True);
        Assert.That(fba0101.Data!.WeightRangeDescription, Is.EqualTo("100g a 250g"));
        Assert.That(fba0101.Data.FinalFreightAmount, Is.EqualTo(15.90m));

        var dba025 = await _service.CalculateAsync(new CalculateAmazonFreightRequest
        {
            ProductPrice = 120.00m,
            RealWeightKg = 0.25m,
            Modality = AmazonModalities.Dba
        });
        Assert.That(dba025.Success, Is.True);
        Assert.That(dba025.Data!.WeightRangeDescription, Is.EqualTo("0-250g"));
        Assert.That(dba025.Data.FinalFreightAmount, Is.EqualTo(19.45m));

        var dba0251 = await _service.CalculateAsync(new CalculateAmazonFreightRequest
        {
            ProductPrice = 120.00m,
            RealWeightKg = 0.251m,
            Modality = AmazonModalities.Dba
        });
        Assert.That(dba0251.Success, Is.True);
        Assert.That(dba0251.Data!.WeightRangeDescription, Is.EqualTo("250g-500g"));
        Assert.That(dba0251.Data.FinalFreightAmount, Is.EqualTo(21.95m));
    }

    [Test]
    public async Task Weight1000Vs1020Vs1110_AppliesAdditionalKgWithCeiling()
    {
        var weight10 = await _service.CalculateAsync(new CalculateAmazonFreightRequest
        {
            ProductPrice = 150.00m,
            RealWeightKg = 10.00m,
            Modality = AmazonModalities.Dba
        });
        Assert.That(weight10.Success, Is.True);
        Assert.That(weight10.Data!.RuleType, Is.EqualTo(AmazonRuleTypes.WeightRange));
        Assert.That(weight10.Data.WeightRangeDescription, Is.EqualTo("9-10kg"));
        Assert.That(weight10.Data.ExcessKg, Is.EqualTo(0));
        Assert.That(weight10.Data.FinalFreightAmount, Is.EqualTo(58.95m));

        var weight1020 = await _service.CalculateAsync(new CalculateAmazonFreightRequest
        {
            ProductPrice = 150.00m,
            RealWeightKg = 10.20m,
            Modality = AmazonModalities.Dba
        });
        Assert.That(weight1020.Success, Is.True);
        Assert.That(weight1020.Data!.RuleType, Is.EqualTo(AmazonRuleTypes.AdditionalKg));
        Assert.That(weight1020.Data.WeightRangeDescription, Is.EqualTo("9-10kg"));
        Assert.That(weight1020.Data.BaseTariff, Is.EqualTo(58.95m));
        Assert.That(weight1020.Data.ExcessKg, Is.EqualTo(1));
        Assert.That(weight1020.Data.AdditionalKgTariff, Is.EqualTo(4.50m));
        Assert.That(weight1020.Data.ExcessKgAmount, Is.EqualTo(4.50m));
        Assert.That(weight1020.Data.FinalFreightAmount, Is.EqualTo(63.45m));

        var weight1110 = await _service.CalculateAsync(new CalculateAmazonFreightRequest
        {
            ProductPrice = 150.00m,
            RealWeightKg = 11.10m,
            Modality = AmazonModalities.Dba
        });
        Assert.That(weight1110.Success, Is.True);
        Assert.That(weight1110.Data!.RuleType, Is.EqualTo(AmazonRuleTypes.AdditionalKg));
        Assert.That(weight1110.Data.ExcessKg, Is.EqualTo(2));
        Assert.That(weight1110.Data.ExcessKgAmount, Is.EqualTo(9.00m));
        Assert.That(weight1110.Data.FinalFreightAmount, Is.EqualTo(67.95m));
    }

    [Test]
    public async Task PriceAtOrAbove200_DbaZone45AndFba_WeightRangeAndAdditionalKg()
    {
        var dba200 = await _service.CalculateAsync(new CalculateAmazonFreightRequest
        {
            ProductPrice = 200.00m,
            RealWeightKg = 0.25m,
            Modality = AmazonModalities.Dba
        });
        Assert.That(dba200.Success, Is.True);
        Assert.That(dba200.Data!.RuleType, Is.EqualTo(AmazonRuleTypes.WeightRange));
        Assert.That(dba200.Data.FinalFreightAmount, Is.EqualTo(23.45m));

        var fba200 = await _service.CalculateAsync(new CalculateAmazonFreightRequest
        {
            ProductPrice = 200.00m,
            RealWeightKg = 0.10m,
            Modality = AmazonModalities.Fba
        });
        Assert.That(fba200.Success, Is.True);
        Assert.That(fba200.Data!.RuleType, Is.EqualTo(AmazonRuleTypes.WeightRange));
        Assert.That(fba200.Data.FinalFreightAmount, Is.EqualTo(16.50m));

        var fba249ExtraKg = await _service.CalculateAsync(new CalculateAmazonFreightRequest
        {
            ProductPrice = 249.90m,
            RealWeightKg = 11.10m,
            Modality = AmazonModalities.Fba
        });
        Assert.That(fba249ExtraKg.Success, Is.True);
        Assert.That(fba249ExtraKg.Data!.RuleType, Is.EqualTo(AmazonRuleTypes.AdditionalKg));
        Assert.That(fba249ExtraKg.Data.BaseTariff, Is.EqualTo(55.40m));
        Assert.That(fba249ExtraKg.Data.ExcessKg, Is.EqualTo(2));
        Assert.That(fba249ExtraKg.Data.AdditionalKgTariff, Is.EqualTo(4.40m));
        Assert.That(fba249ExtraKg.Data.ExcessKgAmount, Is.EqualTo(8.80m));
        Assert.That(fba249ExtraKg.Data.FinalFreightAmount, Is.EqualTo(64.20m));
    }

    [Test]
    public async Task SkuWithLargeDimensions_IgnoresCubicWeightUsesRealWeightOnlyAndReturnsMeasures()
    {
        _db.Products.Add(new Product
        {
            Sku = "AMZ-CAIXA-LEVE",
            Name = "Caixa Grande Leve",
            RealWeightKg = 0.25m,
            LengthCm = 100m,
            WidthCm = 100m,
            HeightCm = 100m,
            UpdatedAt = DateTime.UtcNow
        });
        await _db.SaveChangesAsync();

        var result = await _service.CalculateAsync(new CalculateAmazonFreightRequest
        {
            Sku = "amz-caixa-leve",
            ProductPrice = 100.00m,
            RealWeightKg = 0m,
            Modality = AmazonModalities.Dba
        });

        Assert.That(result.Success, Is.True);
        Assert.That(result.Data!.MeasureSource, Is.EqualTo(FreightConstants.CatalogSkuMeasureSource));
        Assert.That(result.Data.RealWeightKg, Is.EqualTo(0.25m));
        Assert.That(result.Data.LengthCm, Is.EqualTo(100m));
        Assert.That(result.Data.WidthCm, Is.EqualTo(100m));
        Assert.That(result.Data.HeightCm, Is.EqualTo(100m));
        Assert.That(result.Data.WeightRangeDescription, Is.EqualTo("0-250g"));
        Assert.That(result.Data.FinalFreightAmount, Is.EqualTo(19.45m));
    }

    [Test]
    public async Task DynamicConfiguration_UpdatesThresholdsAndFixedFeeWithoutHardcoding()
    {
        var cfg = await _db.AmazonSettings.FirstAsync(c => c.Id == 1);
        cfg.MandatoryFixedFee = 3.50m;
        cfg.WeightTablePriceThreshold = 100m;
        cfg.WeightTableMaxKg = 5m;
        await _db.SaveChangesAsync();

        // Price 90 (< 100 new threshold): uses FIXED when a matching band exists
        var fixedBand = await _db.AmazonTariffs.FirstAsync(t => t.Id == 3);
        fixedBand.MaxPrice = 99.99m;
        await _db.SaveChangesAsync();

        var belowNewThreshold = await _service.CalculateAsync(new CalculateAmazonFreightRequest
        {
            ProductPrice = 90.00m,
            RealWeightKg = 0m,
            Modality = AmazonModalities.Dba
        });
        Assert.That(belowNewThreshold.Success, Is.True);
        Assert.That(belowNewThreshold.Data!.RuleType, Is.EqualTo(AmazonRuleTypes.Fixed));
        Assert.That(belowNewThreshold.Data.MandatoryFixedFee, Is.EqualTo(3.50m));
        Assert.That(belowNewThreshold.Data.FinalFreightAmount, Is.EqualTo(15.45m));

        // Weight 6.2 kg (> 5 kg new limit): 2 excess kg + fixed fee 3.50
        var aboveNewWeight = await _service.CalculateAsync(new CalculateAmazonFreightRequest
        {
            ProductPrice = 120.00m,
            RealWeightKg = 6.20m,
            Modality = AmazonModalities.Dba
        });
        Assert.That(aboveNewWeight.Success, Is.True);
        Assert.That(aboveNewWeight.Data!.RuleType, Is.EqualTo(AmazonRuleTypes.AdditionalKg));
        Assert.That(aboveNewWeight.Data.ExcessKg, Is.EqualTo(2));
        Assert.That(aboveNewWeight.Data.MandatoryFixedFee, Is.EqualTo(3.50m));
        Assert.That(aboveNewWeight.Data.FinalFreightAmount, Is.EqualTo(58.95m + 9.00m + 3.50m));
    }

    [Test]
    public async Task InvalidInputs_ReturnAppropriateStatusCodes()
    {
        var zeroPrice = await _service.CalculateAsync(new CalculateAmazonFreightRequest
        {
            ProductPrice = 0m,
            Modality = AmazonModalities.Dba
        });
        Assert.That(zeroPrice.Success, Is.False);
        Assert.That(zeroPrice.StatusCode, Is.EqualTo(400));

        var invalidModality = await _service.CalculateAsync(new CalculateAmazonFreightRequest
        {
            ProductPrice = 50m,
            Modality = "OUTRA"
        });
        Assert.That(invalidModality.Success, Is.False);
        Assert.That(invalidModality.StatusCode, Is.EqualTo(400));

        var missingWeightAboveLimit = await _service.CalculateAsync(new CalculateAmazonFreightRequest
        {
            ProductPrice = 79m,
            RealWeightKg = 0m,
            Modality = AmazonModalities.Dba
        });
        Assert.That(missingWeightAboveLimit.Success, Is.False);
        Assert.That(missingWeightAboveLimit.StatusCode, Is.EqualTo(400));

        var missingSku = await _service.CalculateAsync(new CalculateAmazonFreightRequest
        {
            Sku = "NAO-EXISTE",
            ProductPrice = 79m,
            RealWeightKg = 0m,
            Modality = AmazonModalities.Dba
        });
        Assert.That(missingSku.Success, Is.False);
        Assert.That(missingSku.StatusCode, Is.EqualTo(404));
    }

    private static void SeedDefaultAmazonData(AppDbContext db)
    {
        db.AmazonSettings.Add(new AmazonSettings
        {
            Id = 1,
            UsesCubicWeight = false,
            WeightTablePriceThreshold = 79m,
            WeightTableMaxKg = 10m,
            DbaReferenceRegion = "ZONA_4_5",
            MandatoryFixedFee = 0m,
            UpdatedAt = DateTime.UtcNow
        });

        db.AmazonTariffs.AddRange(
            // DBA FIXO
            new AmazonTariff { Id = 1, Modality = "DBA", RuleType = "FIXO", WeightRangeDescription = "Qualquer peso", MinPrice = 0m, MaxPrice = 18.99m, MinWeightKg = 0m, MaxWeightKg = 99999m, TariffAmount = 4.50m, CustomerShipping = "PAGO_PELO_CLIENTE" },
            new AmazonTariff { Id = 2, Modality = "DBA", RuleType = "FIXO", WeightRangeDescription = "Qualquer peso", MinPrice = 19.00m, MaxPrice = 29.99m, MinWeightKg = 0m, MaxWeightKg = 99999m, TariffAmount = 8.50m, CustomerShipping = "GRATIS" },
            new AmazonTariff { Id = 3, Modality = "DBA", RuleType = "FIXO", WeightRangeDescription = "Qualquer peso", MinPrice = 30.00m, MaxPrice = 78.99m, MinWeightKg = 0m, MaxWeightKg = 99999m, TariffAmount = 11.95m, CustomerShipping = "GRATIS" },
            // FBA FIXO
            new AmazonTariff { Id = 4, Modality = "FBA", RuleType = "FIXO", WeightRangeDescription = "Qualquer peso", MinPrice = 0m, MaxPrice = 29.99m, MinWeightKg = 0m, MaxWeightKg = 99999m, TariffAmount = 6.50m, CustomerShipping = "GRATIS" },
            new AmazonTariff { Id = 5, Modality = "FBA", RuleType = "FIXO", WeightRangeDescription = "Qualquer peso", MinPrice = 30.00m, MaxPrice = 78.99m, MinWeightKg = 0m, MaxWeightKg = 99999m, TariffAmount = 9.75m, CustomerShipping = "GRATIS" },
            // DBA 79-199.99
            new AmazonTariff { Id = 6, Modality = "DBA", RuleType = "FAIXA_PESO", WeightRangeDescription = "0-250g", MinPrice = 79.00m, MaxPrice = 199.99m, MinWeightKg = 0m, MaxWeightKg = 0.25m, TariffAmount = 19.45m, CustomerShipping = "GRATIS" },
            new AmazonTariff { Id = 7, Modality = "DBA", RuleType = "FAIXA_PESO", WeightRangeDescription = "250g-500g", MinPrice = 79.00m, MaxPrice = 199.99m, MinWeightKg = 0.25m, MaxWeightKg = 0.50m, TariffAmount = 21.95m, CustomerShipping = "GRATIS" },
            new AmazonTariff { Id = 8, Modality = "DBA", RuleType = "FAIXA_PESO", WeightRangeDescription = "9-10kg", MinPrice = 79.00m, MaxPrice = 199.99m, MinWeightKg = 9.00m, MaxWeightKg = 10.00m, TariffAmount = 58.95m, CustomerShipping = "GRATIS" },
            new AmazonTariff { Id = 9, Modality = "DBA", RuleType = "KG_ADICIONAL", WeightRangeDescription = "Kg adicional", MinPrice = 79.00m, MaxPrice = 199.99m, MinWeightKg = 10.00m, MaxWeightKg = 99999m, TariffAmount = 4.50m, CustomerShipping = "GRATIS" },
            // DBA >= 200
            new AmazonTariff { Id = 10, Modality = "DBA", RuleType = "FAIXA_PESO", WeightRangeDescription = "0-250g", MinPrice = 200.00m, MaxPrice = 999999.99m, MinWeightKg = 0m, MaxWeightKg = 0.25m, TariffAmount = 23.45m, CustomerShipping = "GRATIS" },
            new AmazonTariff { Id = 11, Modality = "DBA", RuleType = "FAIXA_PESO", WeightRangeDescription = "9-10kg", MinPrice = 200.00m, MaxPrice = 999999.99m, MinWeightKg = 9.00m, MaxWeightKg = 10.00m, TariffAmount = 72.95m, CustomerShipping = "GRATIS" },
            new AmazonTariff { Id = 12, Modality = "DBA", RuleType = "KG_ADICIONAL", WeightRangeDescription = "Kg adicional", MinPrice = 200.00m, MaxPrice = 999999.99m, MinWeightKg = 10.00m, MaxWeightKg = 99999m, TariffAmount = 5.20m, CustomerShipping = "GRATIS" },
            // FBA 79-199.99
            new AmazonTariff { Id = 13, Modality = "FBA", RuleType = "FAIXA_PESO", WeightRangeDescription = "0 a 100g", MinPrice = 79.00m, MaxPrice = 199.99m, MinWeightKg = 0m, MaxWeightKg = 0.10m, TariffAmount = 14.20m, CustomerShipping = "GRATIS" },
            new AmazonTariff { Id = 14, Modality = "FBA", RuleType = "FAIXA_PESO", WeightRangeDescription = "100g a 250g", MinPrice = 79.00m, MaxPrice = 199.99m, MinWeightKg = 0.10m, MaxWeightKg = 0.25m, TariffAmount = 15.90m, CustomerShipping = "GRATIS" },
            new AmazonTariff { Id = 15, Modality = "FBA", RuleType = "FAIXA_PESO", WeightRangeDescription = "9 a 10kg", MinPrice = 79.00m, MaxPrice = 199.99m, MinWeightKg = 9.00m, MaxWeightKg = 10.00m, TariffAmount = 47.90m, CustomerShipping = "GRATIS" },
            new AmazonTariff { Id = 16, Modality = "FBA", RuleType = "KG_ADICIONAL", WeightRangeDescription = "Kg adicional", MinPrice = 79.00m, MaxPrice = 199.99m, MinWeightKg = 10.00m, MaxWeightKg = 99999m, TariffAmount = 3.90m, CustomerShipping = "GRATIS" },
            // FBA >= 200
            new AmazonTariff { Id = 17, Modality = "FBA", RuleType = "FAIXA_PESO", WeightRangeDescription = "0 a 100g", MinPrice = 200.00m, MaxPrice = 999999.99m, MinWeightKg = 0m, MaxWeightKg = 0.10m, TariffAmount = 16.50m, CustomerShipping = "GRATIS" },
            new AmazonTariff { Id = 18, Modality = "FBA", RuleType = "FAIXA_PESO", WeightRangeDescription = "9 a 10kg", MinPrice = 200.00m, MaxPrice = 999999.99m, MinWeightKg = 9.00m, MaxWeightKg = 10.00m, TariffAmount = 55.40m, CustomerShipping = "GRATIS" },
            new AmazonTariff { Id = 19, Modality = "FBA", RuleType = "KG_ADICIONAL", WeightRangeDescription = "Kg adicional", MinPrice = 200.00m, MaxPrice = 999999.99m, MinWeightKg = 10.00m, MaxWeightKg = 99999m, TariffAmount = 4.40m, CustomerShipping = "GRATIS" });
    }
}

[TestFixture]
public sealed class AmazonEndpointsIntegrationTests
{
    private TestWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;

    [SetUp]
    public void SetUp()
    {
        _factory = new TestWebApplicationFactory();
        _client = _factory.CreateClient();
    }

    [TearDown]
    public void TearDown()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    [Test]
    public async Task AmazonEndpoints_RequireAuthAndEnforceApiKeyScope()
    {
        var configNoAuth = await _client.GetAsync("/api/v1/tarifas/amazon/config");
        Assert.That(configNoAuth.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        var syncNoAuth = await _client.PostAsJsonAsync("/api/v1/tarifas/amazon/sync", new { });
        Assert.That(syncNoAuth.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        var calcNoAuth = await _client.PostAsJsonAsync("/api/v1/frete/amazon/calcular", new { });
        Assert.That(calcNoAuth.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        // Sync API key must not authorize external freight calculation
        _client.DefaultRequestHeaders.Add("X-Api-Key", "sync-test-key");
        var calcWithSyncKey = await _client.PostAsJsonAsync("/api/v1/frete/amazon/calcular", new
        {
            precoProduto = 100m,
            pesoRealKg = 0.25m,
            modalidade = "DBA"
        });
        Assert.That(calcWithSyncKey.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task SyncPushAppsScript_PersistsAtomically_ConfigAndCalculationWork()
    {
        _client.DefaultRequestHeaders.Add("X-Api-Key", "sync-test-key");

        var syncPayload = new
        {
            origem = "AUTOMACAO_SHEETS_TARIFAS_AMAZON",
            configuracao = new
            {
                usaPesoCubado = false,
                limitePrecoTabelaPeso = 79,
                limitePesoTabelaKg = 10,
                regiaoReferenciaDba = "ZONA_4_5",
                taxaFixaObrigatoria = 0
            },
            tarifas = new object[]
            {
                new
                {
                    id = 1,
                    modalidade = "DBA",
                    tipoRegra = "FIXO",
                    descricaoFaixaPeso = "Qualquer peso",
                    precoMin = 0,
                    precoMax = 18.99,
                    pesoMinKg = 0,
                    pesoMaxKg = 99999,
                    tarifa = 4.5,
                    freteCliente = "PAGO_PELO_CLIENTE"
                },
                new
                {
                    id = 2,
                    modalidade = "DBA",
                    tipoRegra = "FAIXA_PESO",
                    descricaoFaixaPeso = "0-250g",
                    precoMin = 79,
                    precoMax = 199.99,
                    pesoMinKg = 0,
                    pesoMaxKg = 0.25,
                    tarifa = 19.45,
                    freteCliente = "GRATIS"
                }
            }
        };

        var syncRes = await _client.PostAsJsonAsync("/api/v1/tarifas/amazon/sync", syncPayload);
        Assert.That(syncRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using (var syncJson = JsonDocument.Parse(await syncRes.Content.ReadAsStringAsync()))
        {
            Assert.That(syncJson.RootElement.GetProperty("origem").GetString(),
                Is.EqualTo("AUTOMACAO_SHEETS_TARIFAS_AMAZON"));
            Assert.That(syncJson.RootElement.GetProperty("inseridos").GetInt32(), Is.EqualTo(2));
            Assert.That(syncJson.RootElement.GetProperty("atualizados").GetInt32(), Is.EqualTo(0));
            Assert.That(syncJson.RootElement.GetProperty("removidos").GetInt32(), Is.EqualTo(0));
        }

        // Batch with an invalid item must return 400 and keep the 2 existing records intact
        var invalidSync = await _client.PostAsJsonAsync("/api/v1/tarifas/amazon/sync", new
        {
            origem = "AUTOMACAO_SHEETS_TARIFAS_AMAZON",
            configuracao = syncPayload.configuracao,
            tarifas = new object[]
            {
                new
                {
                    id = 1,
                    modalidade = "INVALIDA",
                    tipoRegra = "FIXO",
                    descricaoFaixaPeso = "Qualquer peso",
                    precoMin = 0,
                    precoMax = 18.99,
                    pesoMinKg = 0,
                    pesoMaxKg = 99999,
                    tarifa = 4.5,
                    freteCliente = "PAGO_PELO_CLIENTE"
                }
            }
        });
        Assert.That(invalidSync.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        // Batch with absurd tariff (e.g. Google Sheets date serial 46316) must be atomically rejected
        var dateSerialSync = await _client.PostAsJsonAsync("/api/v1/tarifas/amazon/sync", new
        {
            origem = "AUTOMACAO_SHEETS_TARIFAS_AMAZON",
            configuracao = syncPayload.configuracao,
            tarifas = new object[]
            {
                new
                {
                    id = 47,
                    modalidade = "DBA",
                    tipoRegra = "FAIXA_PESO",
                    descricaoFaixaPeso = "1-2kg",
                    precoMin = 150,
                    precoMax = 199.99,
                    pesoMinKg = 1,
                    pesoMaxKg = 2,
                    tarifa = 46316,
                    freteCliente = "GRATIS"
                }
            }
        });
        Assert.That(dateSerialSync.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        // Login via HttpOnly cookie to query config and calculate freight
        _client.DefaultRequestHeaders.Remove("X-Api-Key");
        var cookie = await LoginAdminAsync();
        AuthCookieTestHelper.UseAccessToken(_client, cookie);

        var configRes = await _client.GetAsync("/api/v1/tarifas/amazon/config");
        Assert.That(configRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using (var cfgJson = JsonDocument.Parse(await configRes.Content.ReadAsStringAsync()))
        {
            Assert.That(cfgJson.RootElement.GetProperty("usaPesoCubado").GetBoolean(), Is.False);
            Assert.That(cfgJson.RootElement.GetProperty("limitePrecoTabelaPeso").GetDecimal(), Is.EqualTo(79m));
            Assert.That(cfgJson.RootElement.GetProperty("limitePesoTabelaKg").GetDecimal(), Is.EqualTo(10m));
            Assert.That(cfgJson.RootElement.GetProperty("regiaoReferenciaDba").GetString(), Is.EqualTo("ZONA_4_5"));
            Assert.That(cfgJson.RootElement.GetProperty("taxaFixaObrigatoria").GetDecimal(), Is.EqualTo(0m));
        }

        var calcRes = await _client.PostAsJsonAsync("/api/v1/frete/amazon/calcular", new
        {
            sku = (string?)null,
            precoProduto = 18.99m,
            pesoRealKg = 0m,
            modalidade = "DBA"
        });
        Assert.That(calcRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using (var calcJson = JsonDocument.Parse(await calcRes.Content.ReadAsStringAsync()))
        {
            Assert.That(calcJson.RootElement.GetProperty("modalidade").GetString(), Is.EqualTo("DBA"));
            Assert.That(calcJson.RootElement.GetProperty("tipoRegra").GetString(), Is.EqualTo("FIXO"));
            Assert.That(calcJson.RootElement.GetProperty("freteCliente").GetString(), Is.EqualTo("PAGO_PELO_CLIENTE"));
            Assert.That(calcJson.RootElement.GetProperty("valorFinalFrete").GetDecimal(), Is.EqualTo(4.50m));
        }
    }

    private async Task<string> LoginAdminAsync()
    {
        AuthCookieTestHelper.UseAccessToken(_client, null);
        var login = await _client.PostAsJsonAsync("/api/v1/auth/login", new
        {
            email = "admin@easyfrete.test",
            password = "AdminTeste123!"
        });
        Assert.That(login.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var json = JsonDocument.Parse(await login.Content.ReadAsStringAsync());
        Assert.That(json.RootElement.TryGetProperty("token", out _), Is.False);
        return await AuthCookieTestHelper.ExtractAccessTokenAsync(login);
    }
}
