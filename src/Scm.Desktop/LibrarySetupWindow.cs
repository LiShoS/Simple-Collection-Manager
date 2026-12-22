using Scm.Core;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Scm.Desktop;

// Run after the storage choice and lock, before any first catalogue is written.
internal sealed class LibrarySetupWindow : Window
{
    public string LibraryName { get; private set; } = "";
    public Preferences? InitialSettings { get; private set; }

    public LibrarySetupWindow()
    {
        Title = "Simple Collection Manager";
        Width = Math.Min(800, SystemParameters.WorkArea.Width);
        MinWidth = Math.Min(390, SystemParameters.WorkArea.Width);
        MaxHeight = SystemParameters.WorkArea.Height;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var panel = new StackPanel { Margin = new Thickness(24) };
        Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        panel.Children.Add(new TextBlock { Text = "Create your first library", FontSize = 22, FontWeight = FontWeights.SemiBold });
        panel.Children.Add(new TextBlock
        {
            Text = "A template sets the starting names, types and fields. You can edit them later in Settings.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 4)
        });
        static StackPanel Field(string label, Control control)
        {
            System.Windows.Automation.AutomationProperties.SetName(control, label);
            var stack = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
            stack.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 0, 0, 4) });
            stack.Children.Add(control);
            return stack;
        }
        var name = new TextBox { MaxLength = 60, Text = "My library" };
        var template = new ComboBox { ItemsSource = TemplateStore.Load(App.DataDir), DisplayMemberPath = nameof(TemplateDefinition.Name) };
        var singular = new TextBox { MaxLength = 40 };
        var plural = new TextBox { MaxLength = 40 };
        panel.Children.Add(Field("Library name", name));
        panel.Children.Add(Field("Collection template", template));
        var terms = new Grid();
        terms.ColumnDefinitions.Add(new ColumnDefinition());
        terms.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        terms.ColumnDefinitions.Add(new ColumnDefinition());
        terms.Children.Add(Field("Plural", plural));
        var right = Field("Singular", singular);
        Grid.SetColumn(right, 2);
        terms.Children.Add(right);
        panel.Children.Add(terms);
        var types = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = (Brush)FindResource("Muted"), Margin = new Thickness(0, 14, 0, 0) };
        panel.Children.Add(types);
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = (Brush)FindResource("Accent"), Margin = new Thickness(0, 8, 0, 8) };
        panel.Children.Add(error);
        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(new Button { Content = "Cancel", IsCancel = true, MinWidth = 85 });
        var create = new Button
        {
            Content = "Create library", IsDefault = true,
            Background = (Brush)FindResource("Accent"), Foreground = (Brush)FindResource("Bg")
        };
        buttons.Children.Add(create);
        panel.Children.Add(buttons);
        template.SelectionChanged += (_, _) =>
        {
            if (template.SelectedItem is not TemplateDefinition t) return;
            singular.Text = t.Singular;
            plural.Text = t.Plural;
            types.Text = t.Types.Length == 0 ? "No starting types or optional fields. Add your own after creation." : "Starting types · " + string.Join(", ", t.Types);
        };
        template.SelectedIndex = 0;
        Loaded += (_, _) => { name.Focus(); name.SelectAll(); };
        create.Click += (_, _) =>
        {
            try
            {
                LibraryName = name.Text.Trim();
                ProfileName.Validate(LibraryName);
                InitialSettings = ((TemplateDefinition)template.SelectedItem).Create(singular.Text, plural.Text);
                DialogResult = true;
            }
            catch (ArgumentException ex) { error.Text = ex.Message; }
        };
    }
}
