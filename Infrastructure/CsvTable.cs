using System.Text;

namespace RevUpIQ.Admin.Infrastructure;

// CSV parser: quoted fields, and comma, semicolon or tab separators.
// Blank rows are kept so row index + 1 matches the spreadsheet row.
public static class CsvTable
{
    public static List<string[]> Parse(string text)
    {
        text = text.TrimStart('﻿');
        var delimiter = DetectDelimiter(text);

        var rows = new List<string[]>();
        var row = new List<string>();
        var field = new StringBuilder();
        var inQuotes = false;

        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (inQuotes)
            {
                if (c != '"')
                    field.Append(c);
                else if (i + 1 < text.Length && text[i + 1] == '"')
                {
                    field.Append('"');
                    i++;
                }
                else
                    inQuotes = false;
            }
            else if (c == '"' && field.Length == 0)
                inQuotes = true;
            else if (c == delimiter)
            {
                row.Add(field.ToString());
                field.Clear();
            }
            else if (c == '\r' || c == '\n')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                    i++;
                row.Add(field.ToString());
                field.Clear();
                rows.Add(row.ToArray());
                row.Clear();
            }
            else
                field.Append(c);
        }

        if (field.Length > 0 || row.Count > 0)
        {
            row.Add(field.ToString());
            rows.Add(row.ToArray());
        }

        return rows;
    }

    private static char DetectDelimiter(string text)
    {
        var end = text.IndexOfAny(new[] { '\r', '\n' });
        var header = end < 0 ? text : text[..end];
        return new[] { ',', ';', '\t' }.OrderByDescending(d => header.Count(ch => ch == d)).First();
    }

    // Writes rows as a CSV file Excel, Google Sheets and Numbers open as-is: UTF-8 with
    // a byte order mark (or Excel garbles accents and emoji), comma separated, CRLF.
    public static byte[] Write(IEnumerable<IEnumerable<string?>> rows)
    {
        var text = new StringBuilder();
        foreach (var row in rows)
            text.Append(string.Join(",", row.Select(Field))).Append("\r\n");
        return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(text.ToString())).ToArray();
    }

    private static readonly System.Text.RegularExpressions.Regex PhoneNumber =
        new(@"^\+[0-9 ()-]{6,}$");

    private static string Field(string? value)
    {
        var field = value ?? "";

        // Spreadsheets run a cell that starts with = + - @ as a formula, and players
        // choose their own usernames; a leading ' keeps it text. Phone numbers stay as they are.
        if (field.Length > 0 && "=+-@\t\r".Contains(field[0]) && !PhoneNumber.IsMatch(field))
            field = "'" + field;

        return field.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0
            ? "\"" + field.Replace("\"", "\"\"") + "\""
            : field;
    }
}
