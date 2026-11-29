namespace EasyFrete.Api.Models.Entities;

public class Product
{
    public string Sku { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public decimal RealWeightKg { get; set; }
    public decimal LengthCm { get; set; }
    public decimal WidthCm { get; set; }
    public decimal HeightCm { get; set; }
    public DateTime UpdatedAt { get; set; }
    public string? DriveLink { get; set; }
}
