using System.Windows;
using System.Windows.Media;

namespace Scm.Desktop;
public partial class App
{
    public static void Theme()
    {
        var colors = Pref.Dark ? new[]
        {
            "#14171B",
            "#1C2025",
            "#24292F",
            "#EDF0F3",
            "#A9B2BD",
            "#363D46",
            "#DF720C",
            "#30241C"
        }

        : new[]
        {
            "#F2F4F5",
            "#FFFFFF",
            "#E9EDF0",
            "#182329",
            "#53616B",
            "#CCD4DA",
            "#A34B07",
            "#F5E5D6"
        };
        var keys = new[]
        {
            "Bg",
            "Panel",
            "Field",
            "Fg",
            "Muted",
            "Line",
            "Accent",
            "Selected"
        };
        for (int i = 0; i < keys.Length; i++)
            Current.Resources[keys[i]] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(colors[i])!);
        Current.Resources[SystemColors.WindowBrushKey] = Current.Resources["Field"];
        Current.Resources[SystemColors.WindowTextBrushKey] = Current.Resources["Fg"];
        Current.Resources[SystemColors.ControlBrushKey] = Current.Resources["Panel"];
        Current.Resources[SystemColors.ControlTextBrushKey] = Current.Resources["Fg"];
        Current.Resources[SystemColors.HighlightBrushKey] = Current.Resources["Selected"];
        Current.Resources[SystemColors.HighlightTextBrushKey] = Current.Resources["Fg"];
        Current.Resources[SystemColors.InactiveSelectionHighlightBrushKey] = Current.Resources["Selected"];
        Current.Resources[SystemColors.InactiveSelectionHighlightTextBrushKey] = Current.Resources["Fg"];
        Current.Resources[SystemColors.GrayTextBrushKey] = Current.Resources["Muted"];
        Current.Resources[SystemColors.InfoBrushKey] = Current.Resources["Panel"];
        Current.Resources[SystemColors.InfoTextBrushKey] = Current.Resources["Fg"];
    }
}
