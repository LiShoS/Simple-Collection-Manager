using Scm.Core;
using System.Text;
using System.Text.Json;

// Test-only transport for Chromium integration. Never reads a path from the browser.
internal static class EditorBridge
{
    internal static void Run()
    {
        Console.InputEncoding = new UTF8Encoding(false);
        Console.OutputEncoding = new UTF8Encoding(false);
        var dir = Directory.CreateTempSubdirectory("SCM-editor-test-");
        try
        {
            string file = Path.Combine(dir.FullName, "Library.db");
            var rules = new Preferences();
            var initial = rules.EditorProfile("Game");
            initial.ExtraFields = ["Pages"];
            initial.Rules = [new("Pages","Number",[])];
            rules.SetEditorProfile("Game", initial);
            _ = new Library(file, rules);
            while (Console.ReadLine()is string line)
            {
                try
                {
                    using var doc = JsonDocument.Parse(line);
                    var request = doc.RootElement;
                    var db = new Library(file);
                    CatalogueSettings.Apply(rules,db.ReadCatalogueSettings()!);
                    switch (request.GetProperty("action").GetString())
                    {
                        case "state":
                            break;
                        case "applySettings":
                            var batch = request.GetProperty("data").GetProperty("batch").Deserialize<SettingsBatch>(
                                new JsonSerializerOptions{PropertyNameCaseInsensitive=true})!;
                            var edit = batch.Prepare(rules, db.All(), db.Trash, v =>
                                v.Length==0?v:throw new InvalidOperationException("Images are tested with isolated local fixtures."));
                            db.SaveMany(edit.Items.Concat(edit.RecycledItems),false,edit.Label,edit.Settings,recycledIds:edit.RecycledItems.Select(w=>w.Id).ToHashSet());
                            break;
                        case "saveWork":
                            var work = request.GetProperty("data").GetProperty("work").Deserialize<CatalogueItem>()!;
                            FieldRule.ValidateRows([work], rules);
                            db.Save(work);
                            break;
                        case "undo":
                            db.Undo();
                            break;
                        case "redo":
                            db.Redo();
                            break;
                        default:
                            throw new InvalidOperationException("Unexpected test action.");
                    }

                    var fresh = new Library(file);
                    CatalogueSettings.Apply(rules,fresh.ReadCatalogueSettings()!);
                    Console.WriteLine(JsonSerializer.Serialize(new { works = fresh.All(), rules.CustomLists, rules.TypeEditorProfiles, rules.Profiles }));
                }
                catch (Exception e)
                {
                    Console.WriteLine(JsonSerializer.Serialize(new { error = e.Message }));
                }
            }
        }
        finally
        {
            dir.Delete(true);
        }
    }
}
