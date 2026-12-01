using System.Text;

namespace Energo.Domain.Common;

public sealed class DomainException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

public static class Rules
{
    public static void Require(bool condition, string code, string message)
    {
        if (!condition) throw new DomainException(code, message);
    }

    public static Guid Id(Guid value) { Require(value != Guid.Empty, "invalidId", "Identity cannot be empty."); return value; }
    public static string Text(string value, int max = 500)
    {
        Require(!string.IsNullOrWhiteSpace(value) && value.EnumerateRunes().Count() <= max, "invalidText", $"Text must contain 1..{max} characters.");
        return value.Trim();
    }
    public static decimal NonNegative(decimal value) { Require(value >= 0, "negativeValue", "Value cannot be negative."); return value; }
    public static decimal Positive(decimal value) { Require(value > 0, "nonPositiveValue", "Value must be positive."); return value; }
    public static decimal Fraction(decimal value) { Require(value is >= 0 and <= 1, "invalidFraction", "Fraction must be in [0,1]."); return value; }
    public static T EnumValue<T>(T value) where T : struct, Enum { Require(Enum.IsDefined(value), "invalidEnum", "Unknown value."); return value; }
    public static decimal Decimal(decimal value)
    {
        Require(value > -1_000_000_000_000_000m && value < 1_000_000_000_000_000m && decimal.Round(value, 12) == value, "decimalPrecision", "Decimal exceeds 15 integer or 12 fractional digits.");
        return value;
    }
    public static IReadOnlyList<T> Snapshot<T>(IEnumerable<T> values) => Array.AsReadOnly(values.ToArray());
    public static IReadOnlyList<Guid> Ids(IEnumerable<Guid> values, int max = 200)
    {
        var result = values.Select(Id).ToArray();
        Require(result.Length <= max && result.Distinct().Count() == result.Length, "invalidCollection", "IDs must be unique and within the limit.");
        return Array.AsReadOnly(result);
    }
}
