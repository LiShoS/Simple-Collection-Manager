using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Scm.Core;

namespace Scm.Desktop;
// First launch cannot depend on WebView2, because its browser data is stored in the chosen root.
internal sealed class DataLocationWindow : Window
{
    readonly string installDir;
    readonly TextBox parent;
    readonly TextBlock preview, status;
    readonly Button accept;
    public DataLocation? Selection { get; private set; }

    public DataLocationWindow(string documents, string installDir, string? warning)
    {
        this.installDir = installDir;
        Title = "Simple Collection Manager — Data location";
        Width = Math.Min(720, SystemParameters.WorkArea.Width);
        MinWidth = Math.Min(480, SystemParameters.WorkArea.Width);
        MaxHeight = SystemParameters.WorkArea.Height;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.CanResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ShowInTaskbar = true;
        var panel = new StackPanel
        {
            Margin = new Thickness(24)
        };
        panel.Children.Add(new TextBlock { Text = "Choose where SCM stores its data", FontSize = 21, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(new TextBlock { Text = "Your catalogue, settings, covers and previews are stored here. Your original media stays where it is.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 14) });
        if (!string.IsNullOrWhiteSpace(warning))
            panel.Children.Add(new TextBlock { Text = warning, Foreground = (Brush)Application.Current.Resources["Accent"], TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) });
        parent = new TextBox
        {
            Text = documents,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        var presets = new WrapPanel
        {
            Margin = new Thickness(0, 0, 0, 8)
        };
        Add(presets, "Documents (default)", () => parent.Text = documents);
        Add(presets, "Next to executable", () => parent.Text = installDir);
        panel.Children.Add(presets);
        panel.Children.Add(new TextBlock { Text = "Parent folder" });
        var row = new DockPanel
        {
            LastChildFill = true
        };
        var browse = new Button
        {
            Content = "Browse…",
            MinWidth = 96
        };
        DockPanel.SetDock(browse, Dock.Right);
        row.Children.Add(browse);
        row.Children.Add(parent);
        panel.Children.Add(row);
        panel.Children.Add(new TextBlock { Text = "Data folder", Margin = new Thickness(0, 12, 0, 4) });
        preview = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            FontWeight = FontWeights.SemiBold
        };
        panel.Children.Add(preview);
        status = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 6, 0, 14),
            Foreground = (Brush)Application.Current.Resources["Muted"]
        };
        panel.Children.Add(status);
        var buttons = new WrapPanel
        {
            HorizontalAlignment = HorizontalAlignment.Right
        };
        var cancel = new Button
        {
            Content = "Cancel",
            IsCancel = true,
            MinWidth = 90
        };
        accept = new Button
        {
            Content = "Continue",
            IsDefault = true,
            MinWidth = 110,
            Background = new SolidColorBrush(Color.FromRgb(223, 114, 12)),
            Foreground = new SolidColorBrush(Color.FromRgb(22, 28, 35))
        };
        buttons.Children.Add(cancel);
        buttons.Children.Add(accept);
        panel.Children.Add(buttons);
        Content = new ScrollViewer
        {
            Content = panel,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        parent.TextChanged += (_, _) => Refresh();
        browse.Click += (_, _) =>
        {
            var picker = new Microsoft.Win32.OpenFolderDialog
            {
                Title = "Choose the parent folder for SCM data",
                Multiselect = false
            };
            if (Directory.Exists(parent.Text))
                picker.InitialDirectory = parent.Text;
            if (picker.ShowDialog(this) == true)
                parent.Text = picker.FolderName;
        };
        accept.Click += (_, _) =>
        {
            try
            {
                var choice = DataLocation.FromParent(parent.Text, installDir);
                DataLocation.Prepare(choice.Resolve(installDir));
                Selection = choice;
                DialogResult = true;
            }
            catch (Exception ex)
            {
                status.Text = "Cannot use this folder: " + ex.Message;
            }
        };
        Refresh();
    }

    static void Add(Panel row, string label, Action click)
    {
        var b = new Button
        {
            Content = label
        };
        b.Click += (_, _) => click();
        row.Children.Add(b);
    }

    void Refresh()
    {
        try
        {
            var target = System.IO.Path.Combine(DataLocation.FromParent(parent.Text, installDir).Resolve(installDir),DataLocation.CatalogueDirectoryName);
            preview.Text = target;
            accept.IsEnabled = !File.Exists(target);
            status.Text = File.Exists(target) ? "A file already occupies this path." : Directory.Exists(target) ? "The existing folder will be used. No files will be moved or deleted." : "This folder will be created after you continue.";
        }
        catch (Exception ex)
        {
            preview.Text = "Choose a valid parent folder.";
            status.Text = ex.Message;
            accept.IsEnabled = false;
        }
    }
}
