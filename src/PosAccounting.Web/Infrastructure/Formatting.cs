using System.Globalization;

namespace PosAccounting.Web.Infrastructure;

public static class Formatting
{
    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("en-PK");

    public static string Money(this decimal value, string symbol = "Rs")
        => value < 0 ? $"({symbol} {Math.Abs(value).ToString("N2", Culture)})" : $"{symbol} {value.ToString("N2", Culture)}";

    public static string Amount(this decimal value) => value == 0 ? "-" : value.ToString("N2", Culture);
}
