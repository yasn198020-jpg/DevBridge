using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace MarfaWidgetDesigner;

public sealed class DrawingOverlayWindow : Window
{
    private readonly string _baseImagePath;
    private readonly Action<string> _onSaved;
    private readonly InkCanvas _inkCanvas = new()
    {
        Background = Brushes.Transparent,
        EditingMode = InkCanvasEditingMode.Ink,
        UseCustomCursor = true
    };
    private readonly Image _baseImage = new() { Stretch = Stretch.Fill, IsHitTestVisible = false };
    private readonly Image _existingOverlay = new() { Stretch = Stretch.Fill, IsHitTestVisible = false };
    private readonly TextBox _color = new() { Text = "#FFFF5722", Width = 100, Margin = new Thickness(4) };
    private readonly Slider _brushSize = new() { Minimum = 1, Maximum = 80, Value = 8, Width = 150, TickFrequency = 1, IsSnapToTickEnabled = true };
    private readonly Slider _opacity = new() { Minimum = 1, Maximum = 100, Value = 100, Width = 150, TickFrequency = 1, IsSnapToTickEnabled = true };
    private BitmapSource? _existingOverlayBitmap;
    private int _canvasWidth;
    private int _canvasHeight;

    public DrawingOverlayWindow(string baseImagePath, string existingOverlayPath, Action<string> onSaved)
    {
        _baseImagePath = baseImagePath;
        _onSaved = onSaved;
        Title = "Редактор прозрачной дорисовки";
        Width = 1000;
        Height = 760;
        MinWidth = 720;
        MinHeight = 520;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.FromRgb(23, 26, 32));
        Foreground = Brushes.White;

        var baseBitmap = LoadBitmap(baseImagePath);
        _canvasWidth = baseBitmap?.PixelWidth ?? 512;
        _canvasHeight = baseBitmap?.PixelHeight ?? 512;
        _baseImage.Source = baseBitmap;
        _existingOverlayBitmap = LoadBitmap(existingOverlayPath);
        _existingOverlay.Source = _existingOverlayBitmap;

        var root = new DockPanel { Margin = new Thickness(14) };
        var toolbar = new WrapPanel { Margin = new Thickness(0, 0, 0, 12), VerticalAlignment = VerticalAlignment.Center };
        AddToolButton(toolbar, "Кисть", () => _inkCanvas.EditingMode = InkCanvasEditingMode.Ink);
        AddToolButton(toolbar, "Ластик", () => _inkCanvas.EditingMode = InkCanvasEditingMode.EraseByStroke);
        AddToolButton(toolbar, "Отменить", UndoLastStroke);
        AddToolButton(toolbar, "Очистить всё", ClearAll);
        toolbar.Children.Add(new TextBlock { Text = "Цвет", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 2, 0), Foreground = Brushes.White });
        toolbar.Children.Add(_color);
        toolbar.Children.Add(new TextBlock { Text = "Размер", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 2, 0), Foreground = Brushes.White });
        toolbar.Children.Add(_brushSize);
        toolbar.Children.Add(new TextBlock { Text = "Непрозрачность", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 2, 0), Foreground = Brushes.White });
        toolbar.Children.Add(_opacity);
        DockPanel.SetDock(toolbar, Dock.Top);
        root.Children.Add(toolbar);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        var cancel = new Button { Content = "Закрыть", Padding = new Thickness(18, 8, 18, 8), Margin = new Thickness(0, 0, 8, 0) };
        cancel.Click += (_, _) => Close();
        var save = new Button { Content = "Сохранить PNG", Padding = new Thickness(18, 8, 18, 8), Background = new SolidColorBrush(Color.FromRgb(57, 120, 213)), Foreground = Brushes.White };
        save.Click += Save_Click;
        actions.Children.Add(cancel);
        actions.Children.Add(save);
        DockPanel.SetDock(actions, Dock.Bottom);
        root.Children.Add(actions);

        var workArea = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(48, 53, 62)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(90, 100, 114)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(8),
            Child = new ScrollViewer
            {
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = new Viewbox
                {
                    Stretch = Stretch.Uniform,
                    StretchDirection = StretchDirection.DownOnly,
                    Child = CreateDrawingSurface()
                }
            }
        };
        root.Children.Add(workArea);

        Content = root;
        ApplyDrawingAttributes();
        _color.TextChanged += (_, _) => ApplyDrawingAttributes();
        _brushSize.ValueChanged += (_, _) => ApplyDrawingAttributes();
        _opacity.ValueChanged += (_, _) => ApplyDrawingAttributes();
    }

    private Grid CreateDrawingSurface()
    {
        var surface = new Grid
        {
            Width = _canvasWidth,
            Height = _canvasHeight,
            Background = Brushes.Transparent,
            ClipToBounds = true
        };
        _baseImage.Width = _canvasWidth;
        _baseImage.Height = _canvasHeight;
        _existingOverlay.Width = _canvasWidth;
        _existingOverlay.Height = _canvasHeight;
        _inkCanvas.Width = _canvasWidth;
        _inkCanvas.Height = _canvasHeight;
        _inkCanvas.Background = Brushes.Transparent;
        surface.Children.Add(_baseImage);
        surface.Children.Add(_existingOverlay);
        surface.Children.Add(_inkCanvas);
        return surface;
    }

    private void ApplyDrawingAttributes()
    {
        Color color;
        try
        {
            color = (Color)ColorConverter.ConvertFromString(_color.Text.Trim())!;
        }
        catch
        {
            color = Colors.OrangeRed;
        }

        color.A = (byte)Math.Round(color.A * (_opacity.Value / 100.0));
        _inkCanvas.DefaultDrawingAttributes = new DrawingAttributes
        {
            Color = color,
            Width = _brushSize.Value,
            Height = _brushSize.Value,
            FitToCurve = true,
            IgnorePressure = true,
            IsHighlighter = false
        };
    }

    private static void AddToolButton(Panel panel, string title, Action action)
    {
        var button = new Button { Content = title, Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 6, 0) };
        button.Click += (_, _) => action();
        panel.Children.Add(button);
    }

    private void UndoLastStroke()
    {
        if (_inkCanvas.Strokes.Count > 0)
            _inkCanvas.Strokes.RemoveAt(_inkCanvas.Strokes.Count - 1);
    }

    private void ClearAll()
    {
        _inkCanvas.Strokes.Clear();
        _existingOverlayBitmap = null;
        _existingOverlay.Source = null;
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Сохранить прозрачную дорисовку",
            Filter = "PNG изображение (*.png)|*.png",
            DefaultExt = ".png",
            AddExtension = true,
            FileName = "overlay.png"
        };
        if (dialog.ShowDialog(this) != true)
            return;

        try
        {
            var visual = new DrawingVisual();
            using (var context = visual.RenderOpen())
            {
                var bounds = new Rect(0, 0, _canvasWidth, _canvasHeight);
                if (_existingOverlayBitmap != null)
                    context.DrawImage(_existingOverlayBitmap, bounds);
                _inkCanvas.Strokes.Draw(context);
            }

            var bitmap = new RenderTargetBitmap(_canvasWidth, _canvasHeight, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var stream = File.Create(dialog.FileName))
                encoder.Save(stream);

            _onSaved(dialog.FileName);
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Не удалось сохранить PNG:\n{ex.Message}", "Ошибка",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private static BitmapImage? LoadBitmap(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return null;

        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.UriSource = new Uri(Path.GetFullPath(path), UriKind.Absolute);
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch
        {
            return null;
        }
    }
}
