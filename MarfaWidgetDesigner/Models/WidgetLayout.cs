using System.Collections.ObjectModel;

namespace MarfaWidgetDesigner.Models;

public sealed class WidgetLayout
{
    public int FormatVersion { get; set; } = 2;
    public string Name { get; set; } = "Новый виджет";
    public double Width { get; set; } = 300;
    public double Height { get; set; } = 180;
    public string BackgroundColor { get; set; } = "#00000000";
    public string BelowValueColor { get; set; } = "#FF1976D2";
    public double Threshold1 { get; set; } = 18;
    public string Threshold1Color { get; set; } = "#FF2E7D32";
    public double Threshold2 { get; set; } = 25;
    public string Threshold2Color { get; set; } = "#FFD32F2F";
    public ObservableCollection<WidgetElement> Elements { get; set; } = new();
}

public sealed class WidgetElement
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Type { get; set; } = "value";
    public string Text { get; set; } = "23.5";
    public double X { get; set; } = 0.08;
    public double Y { get; set; } = 0.35;
    public double FontSize { get; set; } = 24;
    public string Color { get; set; } = "#FFFFFFFF";
    public string FontWeight { get; set; } = "Bold";
    public double Opacity { get; set; } = 1.0;
    public string Alignment { get; set; } = "Left";
    // Geometry is normalized to the widget canvas and is used by decorative shapes.
    public double Width { get; set; } = 0.35;
    public double Height { get; set; } = 0.22;
    public double StrokeWidth { get; set; } = 2;
    public bool Filled { get; set; } = true;
    public bool IsVisible { get; set; } = true;
    public double MinValue { get; set; } = 0;
    public double MaxValue { get; set; } = 100;
    public double SweepAngle { get; set; } = 220;
    public long HistoryPeriodMs { get; set; } = 86400000;
    public string Direction { get; set; } = "horizontal";
    public bool ShowValue { get; set; } = true;
    public string ImageData { get; set; } = "";
    public string ImageFit { get; set; } = "contain";
    public bool UseOwnColors { get; set; }
    public string BelowColor { get; set; } = "#FF1976D2";
    public double ElementThreshold1 { get; set; } = 18;
    public string ElementThreshold1Color { get; set; } = "#FF2E7D32";
    public double ElementThreshold2 { get; set; } = 25;
    public string ElementThreshold2Color { get; set; } = "#FFD32F2F";
}
