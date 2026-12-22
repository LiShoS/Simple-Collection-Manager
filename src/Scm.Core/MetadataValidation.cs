using System.Globalization;

namespace Scm.Core;
public static class MetadataValidation
{
    // All write paths accept full dates, calendar months or years.
    public static string? NormalizeDate(string value)
    {
        value = value.Trim();
        if (value.Length == 0)
            return "";
        if (DateOnly.TryParseExact(value, new[] { "yyyy-MM-dd", "dd/MM/yyyy" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            return date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (value.Length == 4 && int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int year) && year >= 1 && year <= 9999)
            return value;
        if (value.Length == 7 && DateOnly.TryParseExact(value + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            return value;
        if (value.Length == 7 && DateOnly.TryParseExact("01/" + value, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
            return date.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        return null;
    }

    public static string Date(string value)
    {
        return NormalizeDate(value) ?? throw new ArgumentException("Enter a valid release date (DD/MM/YYYY), year or year-month.");
    }

    public static string DateSortKey(string value) => NormalizeDate(value) ?? "";
    public static string Year(string value)
    {
        var date = DateSortKey(value);
        return date.Length >= 4 ? date[..4] : "Unknown";
    }

    public static bool SameChoice(string? left, string? right) => string.Equals(left?.Trim(), right?.Trim(), StringComparison.OrdinalIgnoreCase);
}
