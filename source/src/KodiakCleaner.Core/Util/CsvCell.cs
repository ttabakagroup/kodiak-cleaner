namespace KodiakCleaner.Core.Util;

/// <summary>
/// One cell of a CSV file a person opens in a spreadsheet (audit, 2026-12-05). A leading = + - @ (or tab or return) would make
/// Excel or LibreOffice treat a file or program name as a formula, so it gets a leading ' that keeps it plain text.
/// Every CSV export goes through here; Resource Watch's own data files (read back by Kodiak Cleaner) don't.
/// </summary>
public static class CsvCell
{
    public static string Of(string? value, bool alwaysQuote = false)
    {
        value ??= "";
        if (value.Length > 0 && "=+-@\t\r".Contains(value[0])) value = "'" + value;
        return alwaysQuote || value.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0 || value != value.Trim()
            ? "\"" + value.Replace("\"", "\"\"") + "\""
            : value;
    }
}
