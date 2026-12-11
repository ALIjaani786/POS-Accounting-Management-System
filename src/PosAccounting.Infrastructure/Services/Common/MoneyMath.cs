namespace PosAccounting.Infrastructure.Services;

internal static class MoneyMath
{
    public static decimal R2(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Splits <paramref name="amount"/> across lines in proportion to <paramref name="weights"/>, rounded to
    /// cents, with any rounding difference put on the largest line so the parts always add up exactly.
    /// </summary>
    public static decimal[] Allocate(decimal amount, IReadOnlyList<decimal> weights)
    {
        var result = new decimal[weights.Count];
        var total = weights.Sum();
        if (amount == 0 || total == 0 || weights.Count == 0) return result;
        for (var i = 0; i < weights.Count; i++) result[i] = R2(amount * weights[i] / total);
        var diff = amount - result.Sum();
        if (diff != 0)
        {
            var largest = 0;
            for (var i = 1; i < weights.Count; i++) if (weights[i] > weights[largest]) largest = i;
            result[largest] += diff;
        }
        return result;
    }
}
