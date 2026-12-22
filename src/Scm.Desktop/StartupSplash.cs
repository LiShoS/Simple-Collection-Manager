using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Scm.Desktop;
// Native WPF surface; no WebView initialization or external assets required.
public sealed class StartupSplash : Window
{
    readonly TextBlock status;
    bool dismissed;
    static SolidColorBrush Paint(string hex) => new((Color)ColorConverter.ConvertFromString(hex)!);
    public StartupSplash()
    {
        Title = "Simple Collection Manager";
        Width = 440;
        Height = 246;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        Background = Paint("#171C23");
        Closed += (_, _) => dismissed = true;
        var frame = new Border
        {
            BorderBrush = Paint("#36414D"),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(28)
        };
        var layout = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center
        };
        var brand = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center
        };
        var logo = new Image
        {
            Source = new BitmapImage(new Uri("pack://application:,,,/Web/logo.png", UriKind.Absolute)),
            Stretch = Stretch.Uniform,
            Width = 70,
            Height = 70,
            Margin = new Thickness(0, 0, 18, 0),
            SnapsToDevicePixels = true,
            UseLayoutRounding = true
        };
        RenderOptions.SetBitmapScalingMode(logo, BitmapScalingMode.HighQuality);
        brand.Children.Add(logo);
        brand.Children.Add(new TextBlock { Text = "Simple Collection\nManager", FontFamily = new FontFamily("Segoe UI"), FontSize = 23, FontWeight = FontWeights.SemiBold, Foreground = Paint("#EDF0F4"), VerticalAlignment = VerticalAlignment.Center });
        layout.Children.Add(brand);
        status = new TextBlock
        {
            Text = "Opening local library…",
            Foreground = Paint("#ABB9C7"),
            FontSize = 13,
            Margin = new Thickness(0, 28, 0, 12)
        };
        layout.Children.Add(status);
        var progress = new ProgressBar
        {
            IsIndeterminate = true,
            Height = 4,
            Foreground = Paint("#DF720C"),
            Background = Paint("#303B45"),
            BorderThickness = new Thickness(0)
        };
        layout.Children.Add(progress);
        layout.Children.Add(new TextBlock { Text = "Version " + (typeof(StartupSplash).Assembly.GetName().Version?.ToString(3) ?? "Unknown"), Foreground = Paint("#ABB9C7"), FontSize = 11, Margin = new Thickness(0, 16, 0, 0) });
        frame.Child = layout;
        Content = frame;
    }

    public void Dismiss()
    {
        if (dismissed)
            return;
        dismissed = true;
        Close();
    }

    public void SetStage(string text) => status.Text = text;
}
