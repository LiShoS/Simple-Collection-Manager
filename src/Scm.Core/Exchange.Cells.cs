using ClosedXML.Excel;
using System.Security.Cryptography;
using System.Text;

namespace Scm.Core;
public static partial class Exchange
{
    // Excel limits a cell to 32,767 characters. Keep ordinary values directly editable.
    // Store exceptionally long values in numbered UTF-8 chunks with a content digest.
    const string PartsSheet = "SCM_LongValues";
    const string Token = "SCM_LONG_V1_";
    static string Digest(byte[] bytes) => Token + Convert.ToHexString(SHA256.HashData(bytes));
    sealed class LongCells(XLWorkbook book)
    {
        IXLWorksheet? sheet;
        int next = 2;
        readonly HashSet<string> written = new(StringComparer.Ordinal);
        public string Encode(string value)
        {
            if (value.Length < 32767 && !value.StartsWith(Token, StringComparison.Ordinal) && !value.Contains('\r'))
                return value.StartsWith("'") ? "'" + value : value;
            var bytes = Encoding.UTF8.GetBytes(value);
            string key = Digest(bytes);
            if (!written.Add(key))
                return key;
            if (sheet == null)
            {
                sheet = book.AddWorksheet(PartsSheet);
                sheet.Cell(1, 1).Value = "SCM chunk ID";
                sheet.Cell(1, 2).Value = "Position";
                sheet.Cell(1, 3).Value = "UTF-8 Base64";
            }

            const int size = 21000;
            for (int offset = 0; offset < bytes.Length; offset += size)
            {
                sheet.Cell(next, 1).Value = key;
                sheet.Cell(next, 2).Value = offset / size;
                sheet.Cell(next++, 3).Value = Convert.ToBase64String(bytes, offset, Math.Min(size, bytes.Length - offset));
            }

            return key;
        }
    }

    static Dictionary<string, string> ReadLongCells(XLWorkbook book)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!book.TryGetWorksheet(PartsSheet, out var sheet))
            return result;
        if (sheet.Cell(1, 1).GetString() != "SCM chunk ID")
            throw new InvalidDataException("Invalid SCM long-value sheet.");
        var chunks = new Dictionary<string, SortedDictionary<int, string>>(StringComparer.Ordinal);
        foreach (var row in sheet.RowsUsed().Skip(1))
        {
            string key = row.Cell(1).GetString();
            if (!chunks.TryGetValue(key, out var parts))
                chunks[key] = parts = new();
            if (!row.Cell(2).TryGetValue<int>(out int index) || !parts.TryAdd(index, row.Cell(3).GetString()))
                throw new InvalidDataException("Invalid or repeated SCM value chunk.");
        }

        foreach (var(key, parts)in chunks)
        {
            if (!parts.Keys.SequenceEqual(Enumerable.Range(0, parts.Count)))
                throw new InvalidDataException("Missing SCM value chunk.");
            var bytes = Convert.FromBase64String(string.Concat(parts.Values));
            if (Digest(bytes) != key)
                throw new InvalidDataException("Incomplete or damaged SCM long value.");
            result[key] = Encoding.UTF8.GetString(bytes);
        }

        return result;
    }

    static string ReadCell(IXLCell cell, Dictionary<string, string> parts)
    {
        if (cell.DataType == XLDataType.DateTime)
            return cell.GetDateTime().ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        string text = cell.DataType == XLDataType.Text ? cell.GetString() : cell.GetFormattedString();
        if (text.StartsWith(Token, StringComparison.Ordinal) && text.Length == Token.Length + 64)
            return parts.TryGetValue(text, out var full) ? full : throw new InvalidDataException("Missing SCM long-value sheet or chunk.");
        return text;
    }

    // Reading physical lines with TextFieldParser drops blank lines inside quoted notes.
    static IEnumerable<string[]> Records(TextReader input)
    {
        var row = new List<string>();
        var field = new StringBuilder();
        bool quoted = false, closed = false;
        while (input.Read()is int code && code >= 0)
        {
            char ch = (char)code;
            if (quoted)
            {
                if (ch != '"')
                    field.Append(ch);
                else if (input.Peek() == '"')
                {
                    input.Read();
                    field.Append('"');
                }
                else
                {
                    quoted = false;
                    closed = true;
                }

                continue;
            }

            if (ch is ',' or '\r' or '\n')
            {
                row.Add(field.ToString());
                field.Clear();
                closed = false;
                if (ch == ',')
                    continue;
                if (ch == '\r' && input.Peek() == '\n')
                    input.Read();
                if (row.Count != 1 || row[0].Length != 0)
                    yield return row.ToArray();
                row.Clear();
                continue;
            }

            if (closed)
            {
                if (char.IsWhiteSpace(ch))
                    continue;
                throw new InvalidDataException("Unexpected text after a quoted CSV field.");
            }

            if (ch == '"' && field.Length == 0)
                quoted = true;
            else
                field.Append(ch);
        }

        if (quoted)
            throw new InvalidDataException("Unterminated quoted CSV field.");
        if (row.Count > 0 || field.Length > 0 || closed)
        {
            row.Add(field.ToString());
            yield return row.ToArray();
        }
    }
}
