using System.Globalization;
using System.Text.RegularExpressions;

namespace RedmineTimeLogger.Services;

public static partial class HoursParser
{
    /// <summary>Accepts "1.5", "1,5", "1:30", "1h", "1h30m", "90m".</summary>
    public static bool TryParse(string? text, out double hours)
    {
        hours = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var s = text.Trim().ToLowerInvariant();

        var m = ClockRegex().Match(s);
        if (m.Success)
        {
            hours = int.Parse(m.Groups[1].Value) + int.Parse(m.Groups[2].Value) / 60.0;
        }
        else if ((m = UnitsRegex().Match(s)).Success && (m.Groups[1].Success || m.Groups[2].Success))
        {
            if (m.Groups[1].Success) hours += double.Parse(m.Groups[1].Value.Replace(',', '.'), CultureInfo.InvariantCulture);
            if (m.Groups[2].Success) hours += int.Parse(m.Groups[2].Value) / 60.0;
        }
        else if (!double.TryParse(s.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out hours))
        {
            return false;
        }

        hours = Math.Round(hours, 2);
        return hours > 0;
    }

    [GeneratedRegex(@"^(\d{1,2}):([0-5]?\d)$")]
    private static partial Regex ClockRegex();

    [GeneratedRegex(@"^(?:(\d+(?:[.,]\d+)?)\s*h)?\s*(?:(\d+)\s*m(?:in)?)?$")]
    private static partial Regex UnitsRegex();
}

public static class DateParser
{
    private static readonly string[] IsoFormats = ["yyyy-MM-dd", "yyyy/MM/dd", "yyyy.MM.dd", "yyyyMMdd", "yyyy-M-d", "yyyy/M/d"];

    /// <summary>ISO dates first (unambiguous), then the current Windows culture.</summary>
    public static bool TryParse(string? text, out DateOnly date)
    {
        date = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var s = text.Trim();
        if (DateOnly.TryParseExact(s, IsoFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out date)) return true;
        if (DateTime.TryParse(s, CultureInfo.CurrentCulture, DateTimeStyles.AllowWhiteSpaces, out var dt))
        {
            date = DateOnly.FromDateTime(dt);
            return true;
        }
        return false;
    }
}

public static partial class IssueIdParser
{
    /// <summary>Extracts the id from "1234", "#1234" or "#1234 Some subject".</summary>
    public static int? TryParse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var m = IdRegex().Match(text);
        return m.Success && int.TryParse(m.Groups[1].Value, out var id) ? id : null;
    }

    [GeneratedRegex(@"^\s*#?(\d+)\b")]
    private static partial Regex IdRegex();
}
