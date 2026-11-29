namespace EasyFrete.Api.Models.Entities;

public class MagaluSettings
{
    public int Id { get; set; }
    public decimal MandatoryFixedFee { get; set; }
    public decimal TableThreshold { get; set; }
    public decimal UpperTierThreshold { get; set; }
    public decimal BelowThresholdFulfillmentPercent { get; set; }
    public decimal BelowThresholdCollectionPercent { get; set; }
    public decimal CubicWeightDivisor { get; set; }
    public decimal MinimumReputationPercent { get; set; }
    public DateTime UpdatedAt { get; set; }
}
