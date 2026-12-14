using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MarfaWidgetDesigner;

public sealed class BackgroundRemovalWindow : Window
{
    private readonly byte[] _pixels;
    private readonly int _width;
    private readonly int _height;
    private readonly Image _preview;
    private readonly Slider _tolerance;
    private readonly TextBlock _colorLabel;
    private readonly WriteableBitmap _working;
    private Color? _keyColor;
    private bool _sampling;

    public BitmapSource? Result { get; private set; }

    public BackgroundRemovalWindow(BitmapSource source)
    {
        Title = "Удаление однотонного фона";
        Width = 850; Height = 680; MinWidth = 620; MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.FromRgb(32, 38, 47));
        Foreground = Brushes.White;
        var converted = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        _width = converted.PixelWidth; _height = converted.PixelHeight;
        _pixels = new byte[_width * _height * 4];
        converted.CopyPixels(_pixels, _width * 4, 0);
        _working = new WriteableBitmap(_width, _height, 96, 96, PixelFormats.Bgra32, null);

        var root = new DockPanel { Margin = new Thickness(14) };
        Content = root;
        var controls = new StackPanel();
        DockPanel.SetDock(controls, Dock.Bottom);
        root.Children.Add(controls);
        var top = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0,0,0,8) };
        controls.Children.Add(top);
        var sampleButton = new Button { Content = "Пипетка: выбрать цвет", Padding = new Thickness(12,7,12,7), Margin = new Thickness(0,0,10,0) };
        sampleButton.Click += (_, _) => { _sampling = true; _colorLabel.Text = "Щёлкните по фону на изображении"; };
        top.Children.Add(sampleButton);
        _colorLabel = new TextBlock { Text = "Цвет фона не выбран", VerticalAlignment = VerticalAlignment.Center };
        top.Children.Add(_colorLabel);
        controls.Children.Add(new TextBlock { Text = "Допуск цвета (больше — удаляется более широкий диапазон оттенков)", Margin = new Thickness(0,8,0,2) });
        _tolerance = new Slider { Minimum = 0, Maximum = 180, Value = 35, TickFrequency = 5 };
        controls.Children.Add(_tolerance);
        var toleranceValue = new TextBlock { Text = "35", HorizontalAlignment = HorizontalAlignment.Right };
        controls.Children.Add(toleranceValue);
        _tolerance.ValueChanged += (_, e) => { toleranceValue.Text = ((int)e.NewValue).ToString(); RenderPreview(); };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0,12,0,0) };
        controls.Children.Add(buttons);
        var cancel = new Button { Content = "Отмена", Padding = new Thickness(18,8,18,8), Margin = new Thickness(0,0,8,0) };
        cancel.Click += (_, _) => { DialogResult = false; };
        buttons.Children.Add(cancel);
        var apply = new Button { Content = "Применить", Padding = new Thickness(18,8,18,8), Background = new SolidColorBrush(Color.FromRgb(40,105,175)) };
        apply.Click += (_, _) => { if (_keyColor == null) { MessageBox.Show(this, "Сначала выберите цвет фона пипеткой."); return; } Result = _working; DialogResult = true; };
        buttons.Children.Add(apply);

        var drawing = new DrawingGroup();
        drawing.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(238,238,238)), null, new RectangleGeometry(new Rect(0,0,16,16))));
        drawing.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(190,190,190)), null, new RectangleGeometry(new Rect(0,0,8,8))));
        drawing.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(190,190,190)), null, new RectangleGeometry(new Rect(8,8,8,8))));
        var checker = new DrawingBrush(drawing) { TileMode = TileMode.Tile, Viewport = new Rect(0,0,16,16), ViewportUnits = BrushMappingMode.Absolute };
        var host = new Border { Background = checker, BorderBrush = new SolidColorBrush(Color.FromRgb(85,95,110)), BorderThickness = new Thickness(1), Padding = new Thickness(8) };
        root.Children.Add(host);
        var scroll = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        host.Child = scroll;
        _preview = new Image { Source = _working, Stretch = Stretch.Uniform, SnapsToDevicePixels = true };
        _preview.MouseLeftButtonDown += Preview_MouseLeftButtonDown;
        scroll.Content = _preview;
        RenderPreview();
    }

    private void Preview_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (!_sampling) return;
        var point = e.GetPosition(_preview);
        var x = Math.Clamp((int)(point.X * _width / Math.Max(1, _preview.ActualWidth)), 0, _width - 1);
        var y = Math.Clamp((int)(point.Y * _height / Math.Max(1, _preview.ActualHeight)), 0, _height - 1);
        var i = (y * _width + x) * 4;
        _keyColor = Color.FromRgb(_pixels[i + 2], _pixels[i + 1], _pixels[i]);
        _sampling = false;
        _colorLabel.Text = $"Выбран цвет: #{_keyColor.Value.R:X2}{_keyColor.Value.G:X2}{_keyColor.Value.B:X2}";
        RenderPreview();
    }

    private void RenderPreview()
    {
        if (_keyColor == null) { _working.WritePixels(new Int32Rect(0,0,_width,_height), _pixels, _width * 4, 0); return; }
        var output = (byte[])_pixels.Clone();
        var key = _keyColor.Value;
        var threshold = _tolerance.Value;
        var feather = Math.Max(12, threshold * 0.35);
        for (var i = 0; i < output.Length; i += 4)
        {
            var db = _pixels[i] - key.B; var dg = _pixels[i + 1] - key.G; var dr = _pixels[i + 2] - key.R;
            var distance = Math.Sqrt(dr * dr + dg * dg + db * db);
            var alpha = distance <= threshold ? 0 : distance >= threshold + feather ? 255 :
                (byte)Math.Round(255 * (distance - threshold) / feather);
            output[i + 3] = (byte)(_pixels[i + 3] * alpha / 255);
        }
        _working.WritePixels(new Int32Rect(0,0,_width,_height), output, _width * 4, 0);
    }
}
