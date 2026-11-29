namespace EasyFrete.Api.Models.Entities;

public class AmazonTariff
{
    public int Id { get; set; }
    public string Modality { get; set; } = string.Empty;
    public string RuleType { get; set; } = string.Empty;
    public string WeightRangeDescription { get; set; } = string.Empty;
    public decimal MinPrice { get; set; }
    public decimal MaxPrice { get; set; }
    public decimal MinWeightKg { get; set; }
    public decimal MaxWeightKg { get; set; }
    public decimal TariffAmount { get; set; }
    public string CustomerShipping { get; set; } = string.Empty;
}
