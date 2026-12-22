using System.Text.Json;
using Scm.Core;

namespace Scm.Desktop;
public sealed partial class WebShell
{
    void ApplySettings(JsonElement d)
    {
        var layout = LayoutPatch(d.GetProperty("layout"));
        if (Flag(d,"resetWindows"))
        {
            layout.AutomaticWindowSize = true;
            layout.Maximized = false;
            layout.PopupWindows.Clear();
        }
        var changes = d.GetProperty("templates").EnumerateArray().Select(t =>
            (Source: Text(t,"source"), Value: Flag(t,"reset") ? null : Read<TemplateDefinition>(t,"template"))).ToList();
        var transaction = SettingsRecovery.Begin(App.DataDir,App.ProfileDir);
        try
        {
            var edit = Read<SettingsBatch>(d,"batch").Prepare(layout,records.Values,App.Db.Trash,
                path => SettingsRecovery.StageArtwork(App.DataDir,transaction,layout.Root,path));
            TemplateStore.Apply(App.DataDir, changes);
            edit.Settings.Save(App.SettingsFile);
            SettingsRecovery.PublishArtwork(App.DataDir,transaction);
            App.CommitCatalogue(edit.Items.Concat(edit.RecycledItems),edit.Settings,edit.Label,settingsTransaction:transaction,recycledIds:edit.RecycledItems.Select(w=>w.Id).ToHashSet());
        }
        finally
        {
            SettingsRecovery.Recover(App.DataDir,App.ProfileDir,App.Db);
        }
    }
}
