namespace AchievementPlatePlugin.Extensions;

public static class StringExtensions
{
    /// <summary>
    /// Returns the substring before the first space. If input is null or empty, returns an empty string.
    /// </summary>
    public static string RemoveAfterFirstSpace(this string? input)
    {
        if (string.IsNullOrEmpty(input))
            return input ?? string.Empty;

        var idx = input.IndexOf(' ');
        return idx < 0 ? input : input[..idx];
    }
    /// <summary>
    /// Formats a nullable integer with thousand separators (e.g. 1,000). Returns an empty string for null.
    /// </summary>
    public static string FormatWithCommas(this int? value)
    {
        return value.HasValue ? value.Value.ToString("N0") : string.Empty;
    }
}
