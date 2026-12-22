using ClosedXML.Excel;
using System.Text;
using System.Text.Json;

namespace Scm.Core;
public static partial class Exchange
{
    static readonly string[] Fields =
    {
        "Id",
        "PrimaryTitle",
        "AlternativeTitles",
        "Creator",
        "Circle",
        "Developer",
        "Collection",
        "Franchise",
        "Date",
        "Type",
        "Genres",
        "Engine",
        "Status",
        "RJ",
        "RE",
        "Cover",
        "Notes",
        "Custom",
        "Editions",
        "Favorite",
        "Bookmark",
        "Rating",
        "Tags",
        "Previews"
    };
    const string WorkbookFormat = "SCM_Format";
    const string WorkbookVersion = "SCM_XLSX_2";
    static readonly HashSet<string> FieldNames = new(Fields, StringComparer.OrdinalIgnoreCase);
    static readonly System.Reflection.PropertyInfo[] ScalarFields = Fields
        .Where(f => f != "Id").Select(f => typeof(CatalogueItem).GetProperty(f)!)
        .Where(property => property.PropertyType == typeof(string)).ToArray();
    static readonly JsonSerializerOptions StrictJson = new()
    {
        AllowDuplicateProperties = false,
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow
    };

    static T Decode<T>(string text) => JsonSerializer.Deserialize<T>(text, StrictJson)
        ?? throw new InvalidDataException("A structured cell cannot contain null.");

    public static List<CatalogueItem> Read(string path, string defaultType = "Game", Preferences? preferences = null)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext is not ".xlsx" and not ".csv")
            throw new InvalidDataException("Choose an XLSX or CSV catalogue.");
        if (ext == ".xlsx")
        {
            using var book = new XLWorkbook(path);
            var sheet = book.Worksheets.FirstOrDefault(x => x.Name.Equals("Catalog", StringComparison.OrdinalIgnoreCase)) ?? book.Worksheet(1);
            bool exported = book.TryGetWorksheet(WorkbookFormat, out var stamp);
            if (exported && stamp!.Cell(1, 1).GetString() != WorkbookVersion)
                throw new InvalidDataException("Unsupported SCM workbook format.");
            var parts = ReadLongCells(book);
            var range = sheet.RangeUsed();
            if (range == null)
                return new();
            var first = sheet.FirstRowUsed()!.RowNumber();
            int last = sheet.LastColumnUsed()!.ColumnNumber();
            var headers = Enumerable.Range(1, last).Select(i => sheet.Cell(first, i).GetString()).ToArray();
            int end = sheet.LastRowUsed()!.RowNumber();
            IEnumerable<string[]> WorkbookRows()
            {
                for (int i = first + 1; i <= end; i++)
                    yield return Enumerable.Range(1, last).Select(j =>
                    {
                        var c = sheet.Cell(i, j);
                        return ReadCell(c, parts);
                    }).ToArray();
            }

            return Parse(headers, WorkbookRows(), defaultType, preferences, exported);
        }

        using var input = new StreamReader(path, Encoding.UTF8, true);
        using var parser = Records(input).GetEnumerator();
        var h = parser.MoveNext() ? parser.Current : Array.Empty<string>();
        bool escaped = h.SequenceEqual(Fields.Append(CsvMarker));
        if (!escaped && h.Any(x => x.StartsWith("SCM_CSV_Escape_", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Unsupported SCM CSV format. Import a current export or an external catalogue.");
        if (escaped)
            h = h[..^1];
        IEnumerable<string[]> CsvRows()
        {
            int row = 1;
            while (parser.MoveNext())
            {
                row++;
                var cells = parser.Current;
                if (escaped)
                {
                    if (cells.Length != h.Length + 1 || cells[^1] != "1")
                        throw new InvalidDataException("Invalid SCM CSV escape marker in row " + row + ".");
                    cells = cells.Take(h.Length).Select(UnescapeCsvText).ToArray();
                }

                if (cells.Length != h.Length)
                    throw new InvalidDataException($"Import row {row}: expected {h.Length} columns, found {cells.Length}.");
                yield return cells;
            }
        }

        return Parse(h, CsvRows(), defaultType, preferences, escaped);
    }

    static List<CatalogueItem> Parse(string[] header, IEnumerable<string[]> rows, string defaultType, Preferences? preferences, bool exported)
    {
        var columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < header.Length; i++)
        {
            var name = header[i].Trim();
            if (name.Length == 0 || !columns.TryAdd(name, i))
                throw new InvalidDataException($"Column {i + 1} needs a unique, nonempty header.");
        }
        if (!columns.ContainsKey("PrimaryTitle"))
            throw new InvalidDataException("Include a PrimaryTitle column for the title of each record.");
        if (exported && !FieldNames.SetEquals(columns.Keys) || !exported && columns.ContainsKey("Id"))
            throw new InvalidDataException("Unsupported SCM export. Use a current export or an external file without the reserved Id column.");
        var extra = columns.Where(pair => !FieldNames.Contains(pair.Key)).ToArray();
        var list = new List<CatalogueItem>();
        int row = 1;
        foreach (var cells in rows)
        {
            row++;
            if (cells.All(string.IsNullOrWhiteSpace))
                continue;
            var w = new CatalogueItem { Type = defaultType };
            string Get(string key) => columns.TryGetValue(key, out int index) ? cells[index] : "";

            try
            {
                foreach (var field in ScalarFields)
                {
                    var value = Get(field.Name);
                    if (value.Length > 0 || field.Name == "Status" && columns.ContainsKey("Status"))
                        field.SetValue(w, value);
                }

                if (Get("favorite")is { Length: > 0 } fav)
                    w.Favorite = bool.Parse(fav);
                if (Get("bookmark")is { Length: > 0 } bm)
                    w.Bookmark = bool.Parse(bm);
                if (Get("rating")is { Length: > 0 } rating)
                    w.Rating = int.Parse(rating, System.Globalization.CultureInfo.InvariantCulture);
                if (Get("alternativetitles")is { Length: > 0 } titles)
                    w.AlternativeTitles = Decode<List<AlternativeTitle>>(titles);
                if (Get("genres") is { Length: > 0 } genres)
                    w.Genres = Decode<List<string>>(genres);
                if (Get("tags")is { Length: > 0 } tags)
                    w.Tags = Decode<List<string>>(tags);
                if (Get("previews")is { Length: > 0 } previews)
                    w.Previews = Decode<List<string>>(previews);
                if (Get("custom")is { Length: > 0 } custom)
                    w.Custom = Decode<Dictionary<string, string>>(custom);
                if (Get("editions")is { Length: > 0 } editions)
                    w.Editions = Decode<List<Edition>>(editions);
                foreach (var (name, index) in extra)
                {
                    if (string.IsNullOrWhiteSpace(cells[index])) continue;
                    if (!w.Custom.TryAdd(name, cells[index]))
                        throw new InvalidDataException("Duplicate custom field " + name);
                }

                if (preferences == null)
                {
                    w.Date = MetadataValidation.Date(w.Date);
                    w.Validate();
                }
                else FieldRule.ValidateRows([w], preferences);
                list.Add(w);
            }
            catch (Exception e)
            {
                throw new InvalidDataException($"Import row {row}: {e.Message}", e);
            }
        }

        return list;
    }

    static string Value(CatalogueItem w, string field) => field switch
    {
        "Genres" => JsonSerializer.Serialize(w.Genres),
        "AlternativeTitles" => JsonSerializer.Serialize(w.AlternativeTitles),
        "Tags" => JsonSerializer.Serialize(w.Tags),
        "Previews" => JsonSerializer.Serialize(w.Previews),
        "Custom" => JsonSerializer.Serialize(w.Custom),
        "Editions" => JsonSerializer.Serialize(w.Editions),
        _ => typeof(CatalogueItem).GetProperty(field)!.GetValue(w)?.ToString() ?? ""
    };
    const string CsvMarker = "SCM_CSV_Escape_v4";
    static bool NeedsCsvEscape(string s)
    {
        if (s.StartsWith("'"))
            return true;
        var first = s.TrimStart();
        return s.StartsWith("\t") || s.StartsWith("\r") || s.StartsWith("\n") || first.Length > 0 && "=+-@".Contains(first[0]);
    }

    static string EscapeCsvText(string s) => NeedsCsvEscape(s) ? "'" + s : s;
    static string UnescapeCsvText(string s) => s.StartsWith("'") && NeedsCsvEscape(s[1..]) ? s[1..] : s;
    static string Csv(string s) => "\"" + s.Replace("\"", "\"\"") + "\"";
    public static void Write(string path, IEnumerable<CatalogueItem> works)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext is not ".xlsx" and not ".csv")
            throw new InvalidDataException("Export requires an XLSX or CSV extension.");
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            if (Path.GetExtension(path).Equals(".xlsx", StringComparison.OrdinalIgnoreCase))
            {
                using var book = new XLWorkbook();
                var sheet = book.AddWorksheet("Catalog");
                var stamp = book.AddWorksheet(WorkbookFormat);
                stamp.Cell(1, 1).Value = WorkbookVersion;
                stamp.Hide();
                var parts = new LongCells(book);
                for (int j = 0; j < Fields.Length; j++)
                    sheet.Cell(1, j + 1).Value = Fields[j];
                int i = 2;
                foreach (var w in works)
                {
                    for (int j = 0; j < Fields.Length; j++)
                        sheet.Cell(i, j + 1).Value = parts.Encode(Value(w, Fields[j]));
                    i++;
                }

                sheet.Row(1).Style.Font.Bold = true;
                sheet.SheetView.FreezeRows(1);
                sheet.Columns().Width = 22;
                using var stream = File.Create(temp);
                book.SaveAs(stream);
            }
            else
            {
                using var writer = new StreamWriter(temp, false, new UTF8Encoding(true));
                writer.WriteLine(string.Join(",", Fields.Append(CsvMarker).Select(Csv)));
                foreach (var w in works)
                    writer.WriteLine(string.Join(",", Fields.Select(f => Csv(EscapeCsvText(Value(w, f)))).Append(Csv("1"))));
            }

            File.Move(temp, path, true);
        }
        finally
        {
            if (File.Exists(temp))
                File.Delete(temp);
        }
    }
}
