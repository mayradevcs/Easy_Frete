namespace EasyFrete.Api.Models.Entities;

public class MagaluTariff
{
    public int Id { get; set; }
    public string RangeDescription { get; set; } = string.Empty;
    public decimal MinWeightKg { get; set; }
    public decimal MaxWeightKg { get; set; }

    // Mid price tier
    public decimal MidTierNoDiscount { get; set; }
    public decimal MidTierWithDiscount97 { get; set; }
    public decimal MidTierFulfillment { get; set; }

    // Upper price tier
    public decimal UpperTierNoDiscount { get; set; }
    public decimal UpperTierWithDiscount97 { get; set; }
    public decimal UpperTierFulfillment { get; set; }
}
