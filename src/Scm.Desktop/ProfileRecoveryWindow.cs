using Scm.Core;
using System.Windows;
using System.Windows.Controls;

namespace Scm.Desktop;
// Escape hatch for an unavailable or damaged active profile. Never deletes or recreates it.
internal sealed class ProfileRecoveryWindow : Window
{
    public string SelectedProfile { get; private set; } = "";
    public bool CreateProfile { get; private set; }
    public string? BackupPath { get; private set; }

    public ProfileRecoveryWindow(string failed, string error, IEnumerable<string> profiles)
    {
        Title = "Open a library profile";
        Width = Math.Min(780, SystemParameters.WorkArea.Width);
        Height = Math.Min(520, SystemParameters.WorkArea.Height);
        MinWidth = Math.Min(480, SystemParameters.WorkArea.Width);
        MinHeight = Math.Min(320, SystemParameters.WorkArea.Height);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ShowInTaskbar = false;
        Topmost = true;
        var panel = new DockPanel
        {
            Margin = new Thickness(18)
        };
        var buttons = new WrapPanel
        {
            HorizontalAlignment = HorizontalAlignment.Right
        };
        DockPanel.SetDock(buttons, Dock.Bottom);
        panel.Children.Add(buttons);
        var content = new StackPanel();
        content.Children.Add(new TextBlock { Text = "Could not open " + failed, FontWeight = FontWeights.SemiBold, FontSize = 18, TextWrapping = TextWrapping.Wrap });
        content.Children.Add(new TextBlock { Text = error, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 12) });
        content.Children.Add(new TextBlock { Text = "Select a profile to restore from a backup, open another profile, retry, or create an empty recovery profile. A replaced database is retained in RecoveryCopies.", TextWrapping = TextWrapping.Wrap });
        var names = profiles.ToList();
        if (!names.Any(x => string.Equals(x, failed, StringComparison.OrdinalIgnoreCase)) && !string.IsNullOrWhiteSpace(failed))
        {
            try
            {
                ProfileName.Validate(failed);
                names.Add(failed);
            }
            catch (ArgumentException)
            {
            }
        }

        var list = new ComboBox
        {
            ItemsSource = names,
            Margin = new Thickness(0, 12, 0, 0)
        };
        list.SelectedItem = names.FirstOrDefault(x => string.Equals(x, failed, StringComparison.OrdinalIgnoreCase)) ?? names.FirstOrDefault();
        content.Children.Add(list);
        panel.Children.Add(new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        void Add(string label, Action action)
        {
            var button = new Button
            {
                Content = label,
                Margin = new Thickness(3),
                Padding = new Thickness(10, 6, 10, 6)
            };
            button.Click += (_, _) => action();
            buttons.Children.Add(button);
        }

        Add("Open selected", () =>
        {
            if (list.SelectedItem is string name)
            {
                SelectedProfile = name;
                DialogResult = true;
            }
        });
        Add("Restore backup…", () =>
        {
            if (list.SelectedItem is not string target)
                return;
            var file = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Choose a database or full SCM backup",
                Filter = "SCM backups|*.db;*.bak;*.zip|SQLite database|*.db;*.bak|Full SCM backup|*.zip",
                CheckFileExists = true
            };
            if (file.ShowDialog(this) != true)
                return;
            var info = System.IO.Path.GetExtension(file.FileName).Equals(".zip", StringComparison.OrdinalIgnoreCase) ? "The selected profile's catalogue and required managed artwork will be recovered. Other profiles are unchanged." : "This restores only the catalogue. Database backups do not contain artwork.";
            if (MessageBox.Show(this, "Restore profile " + target + "? " + info + " The previous database will be preserved.", "Restore backup", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                return;
            SelectedProfile = target;
            BackupPath = file.FileName;
            DialogResult = true;
        });
        Add("Retry", () =>
        {
            SelectedProfile = failed;
            DialogResult = true;
        });
        Add("New empty profile", () =>
        {
            if (MessageBox.Show(this, "Create a separate empty profile? The existing library will remain untouched.", "New recovery profile", MessageBoxButton.YesNo) != MessageBoxResult.Yes)
                return;
            SelectedProfile = "Recovery-" + Guid.NewGuid().ToString("N")[..8];
            CreateProfile = true;
            DialogResult = true;
        });
        Add("Exit", () => DialogResult = false);
        Content = panel;
    }
}
