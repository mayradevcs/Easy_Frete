using System.Globalization;

namespace EasyFrete.Api.Services.Formatting;

internal static class FreightFormattingHelpers
{
    private static readonly NumberFormatInfo PtBrNumberFormat = new()
    {
        NumberDecimalSeparator = ",",
        NumberGroupSeparator = ".",
        NumberGroupSizes = [3]
    };

    // Ensures at least 2 decimal places (1.5 -> 1.50) for monetary JSON serialization.
    public static decimal Money(decimal value) => Math.Round(value, 2) + 0.00m;

    // Ensures at least 1 decimal place (20 -> 20.0) for measurement JSON serialization.
    public static decimal Measure(decimal value) => Math.Round(value, 3) + 0.0m;

    public static string FormatBrl(decimal value) => string.Create(PtBrNumberFormat, $"R$ {value:N2}");

    public static string FormatPercent(decimal value) =>
        value % 1m == 0m
            ? ((int)value).ToString(PtBrNumberFormat)
            : value.ToString("0.##", PtBrNumberFormat);
}
