namespace EasyFrete.Api.Models.Entities;

public class AmazonSettings
{
    public int Id { get; set; }
    public bool UsesCubicWeight { get; set; }
    public decimal WeightTablePriceThreshold { get; set; }
    public decimal WeightTableMaxKg { get; set; }
    public string DbaReferenceRegion { get; set; } = string.Empty;
    public decimal MandatoryFixedFee { get; set; }
    public DateTime UpdatedAt { get; set; }
}
