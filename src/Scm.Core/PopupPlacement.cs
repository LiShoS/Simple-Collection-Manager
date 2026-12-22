namespace Scm.Core;
public sealed class PopupPlacement
{
    public double Left { get; set; }
    public double Top { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }
    public bool Maximized { get; set; }
    public bool Automatic { get; set; } = true;
    public bool IsValid => double.IsFinite(Left) && double.IsFinite(Top) && double.IsFinite(Width) && double.IsFinite(Height) && Width >= 100 && Height >= 100 && Width <= 100000 && Height <= 100000;
}
