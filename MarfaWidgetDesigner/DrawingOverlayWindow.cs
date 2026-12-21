using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Microsoft.Win32;

namespace MarfaWidgetDesigner;

public sealed class DrawingOverlayWindow : Window
{
    private enum ToolMode { Brush, Eraser, Line, Rectangle, Ellipse, Arrow }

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
    private readonly Canvas _shapePreview = new() { IsHitTestVisible = false };
    private readonly TextBox _color = new() { Text = "#FFFF5722", Width = 100, Margin = new Thickness(4) };
    private readonly Slider _brushSize = new() { Minimum = 1, Maximum = 80, Value = 8, Width = 130, TickFrequency = 1, IsSnapToTickEnabled = true };
    private readonly Slider _opacity = new() { Minimum = 1, Maximum = 100, Value = 100, Width = 130, TickFrequency = 1, IsSnapToTickEnabled = true };
    private readonly Stack<StrokeCollection> _undo = new();
    private readonly Stack<StrokeCollection> _redo = new();
    private BitmapSource? _existingOverlayBitmap;
    private int _canvasWidth;
    private int _canvasHeight;
    private ToolMode _mode = ToolMode.Brush;
    private bool _shapeInProgress;
    private Point _shapeStart;
    private Path? _previewPath;

    public DrawingOverlayWindow(string baseImagePath, string existingOverlayPath, Action<string> onSaved)
    {
        _baseImagePath = baseImagePath;
        _onSaved = onSaved;
        Title = "Редактор прозрачной дорисовки";
        Width = 1050;
        Height = 780;
        MinWidth = 760;
        MinHeight = 560;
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
        var toolbar = new WrapPanel { Margin = new Thickness(0, 0, 0, 10), VerticalAlignment = VerticalAlignment.Center };
        AddToolButton(toolbar, "Кисть", () => SetMode(ToolMode.Brush));
        AddToolButton(toolbar, "Ластик", () => SetMode(ToolMode.Eraser));
        AddToolButton(toolbar, "Линия", () => SetMode(ToolMode.Line));
        AddToolButton(toolbar, "Прямоугольник", () => SetMode(ToolMode.Rectangle));
        AddToolButton(toolbar, "Круг", () => SetMode(ToolMode.Ellipse));
        AddToolButton(toolbar, "Стрелка", () => SetMode(ToolMode.Arrow));
        AddToolButton(toolbar, "Отменить", Undo);
        AddToolButton(toolbar, "Повторить", Redo);
        AddToolButton(toolbar, "Очистить рисунок", ClearDrawing);

        toolbar.Children.Add(new TextBlock { Text = "Цвет", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 2, 0), Foreground = Brushes.White });
        toolbar.Children.Add(_color);
        AddColorSwatch(toolbar, "#FFFF5722");
        AddColorSwatch(toolbar, "#FF4CAF50");
        AddColorSwatch(toolbar, "#FF2196F3");
        AddColorSwatch(toolbar, "#FFFFEB3B");
        AddColorSwatch(toolbar, "#FFFFFFFF");
        toolbar.Children.Add(new TextBlock { Text = "Размер", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 2, 0), Foreground = Brushes.White });
        toolbar.Children.Add(_brushSize);
        toolbar.Children.Add(new TextBlock { Text = "Прозрачность", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 2, 0), Foreground = Brushes.White });
        toolbar.Children.Add(_opacity);
        DockPanel.SetDock(toolbar, Dock.Top);
        root.Children.Add(toolbar);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
        var cancel = new Button { Content = "Закрыть", Padding = new Thickness(18, 8, 18, 8), Margin = new Thickness(0, 0, 8, 0) };
        cancel.Click += (_, _) => Close();
        var save = new Button { Content = "Сохранить PNG", Padding = new Thickness(18, 8, 18, 8), Background = new SolidColorBrush(Color.FromRgb(57, 120, 213)), Foreground = Brushes.White };
        save.Click += Save_Click;
        actions.Children.Add(cancel);
        actions.Children.Add(save);
        DockPanel.SetDock(actions, Dock.Bottom);
        root.Children.Add(actions);

        var surface = CreateDrawingSurface();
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
                    Child = surface
                }
            }
        };
        root.Children.Add(workArea);
        Content = root;

        ApplyDrawingAttributes();
        _color.TextChanged += (_, _) => ApplyDrawingAttributes();
        _brushSize.ValueChanged += (_, _) => ApplyDrawingAttributes();
        _opacity.ValueChanged += (_, _) => ApplyDrawingAttributes();
        _inkCanvas.PreviewMouseLeftButtonDown += Canvas_MouseDown;
        _inkCanvas.PreviewMouseMove += Canvas_MouseMove;
        _inkCanvas.PreviewMouseLeftButtonUp += Canvas_MouseUp;
        _inkCanvas.StrokeCollected += (_, _) => { _redo.Clear(); };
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
        _shapePreview.Width = _canvasWidth;
        _shapePreview.Height = _canvasHeight;
        surface.Children.Add(_baseImage);
        surface.Children.Add(_existingOverlay);
        surface.Children.Add(_inkCanvas);
        surface.Children.Add(_shapePreview);
        return surface;
    }

    private void SetMode(ToolMode mode)
    {
        _mode = mode;
        _inkCanvas.EditingMode = mode switch
        {
            ToolMode.Brush => InkCanvasEditingMode.Ink,
            ToolMode.Eraser => InkCanvasEditingMode.EraseByStroke,
            _ => InkCanvasEditingMode.None
        };
        Title = mode switch
        {
            ToolMode.Brush => "Редактор дорисовки — кисть",
            ToolMode.Eraser => "Редактор дорисовки — ластик",
            ToolMode.Line => "Редактор дорисовки — линия",
            ToolMode.Rectangle => "Редактор дорисовки — прямоугольник",
            ToolMode.Ellipse => "Редактор дорисовки — круг",
            _ => "Редактор дорисовки — стрелка"
        };
    }

    private void ApplyDrawingAttributes()
    {
        Color color;
        try { color = (Color)ColorConverter.ConvertFromString(_color.Text.Trim())!; }
        catch { color = Colors.OrangeRed; }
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
        var button = new Button { Content = title, Padding = new Thickness(9, 6, 9, 6), Margin = new Thickness(0, 0, 5, 5) };
        button.Click += (_, _) => action();
        panel.Children.Add(button);
    }

    private void AddColorSwatch(Panel panel, string color)
    {
        var swatch = new Button
        {
            Width = 22,
            Height = 22,
            Margin = new Thickness(1, 0, 1, 0),
            Padding = new Thickness(0),
            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color)!),
            BorderBrush = Brushes.Gray,
            BorderThickness = new Thickness(1),
            ToolTip = color
        };
        swatch.Click += (_, _) => _color.Text = color;
        panel.Children.Add(swatch);
    }

    private void Canvas_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_mode is ToolMode.Brush or ToolMode.Eraser)
        {
            PushUndo();
            return;
        }

        _shapeStart = e.GetPosition(_inkCanvas);
        _shapeInProgress = true;
        _inkCanvas.CaptureMouse();
        _previewPath = new Path
        {
            Stroke = CreateBrush(),
            StrokeThickness = _brushSize.Value,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round
        };
        _shapePreview.Children.Clear();
        _shapePreview.Children.Add(_previewPath);
        UpdateShapePreview(e.GetPosition(_inkCanvas));
        e.Handled = true;
    }

    private void Canvas_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_shapeInProgress || e.LeftButton != MouseButtonState.Pressed)
            return;
        UpdateShapePreview(e.GetPosition(_inkCanvas));
        e.Handled = true;
    }

    private void Canvas_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_shapeInProgress)
            return;
        var end = e.GetPosition(_inkCanvas);
        _shapeInProgress = false;
        _inkCanvas.ReleaseMouseCapture();
        _shapePreview.Children.Clear();
        AddShapeStrokes(_shapeStart, end);
        e.Handled = true;
    }

    private void UpdateShapePreview(Point end)
    {
        if (_previewPath == null) return;
        _previewPath.Data = CreateGeometry(_shapeStart, end);
    }

    private Geometry CreateGeometry(Point start, Point end)
    {
        var left = Math.Min(start.X, end.X);
        var top = Math.Min(start.Y, end.Y);
        var width = Math.Abs(end.X - start.X);
        var height = Math.Abs(end.Y - start.Y);
        return _mode switch
        {
            ToolMode.Line => new LineGeometry(start, end),
            ToolMode.Rectangle => new RectangleGeometry(new Rect(left, top, width, height)),
            ToolMode.Ellipse => new EllipseGeometry(new Rect(left, top, width, height)),
            ToolMode.Arrow => new PathGeometry(new[]
            {
                new PathFigure(start, new PathSegment[]
                {
                    new LineSegment(end, true),
                    new LineSegment(ArrowPoint(end, start, 18, 0.55), true),
                    new LineSegment(end, true),
                    new LineSegment(ArrowPoint(end, start, 18, -0.55), true)
                }, false)
            }),
            _ => Geometry.Empty
        };
    }

    private static Point ArrowPoint(Point tip, Point from, double length, double angle)
    {
        var dx = from.X - tip.X;
        var dy = from.Y - tip.Y;
        var baseAngle = Math.Atan2(dy, dx) + angle;
        return new Point(tip.X + length * Math.Cos(baseAngle), tip.Y + length * Math.Sin(baseAngle));
    }

    private void AddShapeStrokes(Point start, Point end)
    {
        PushUndo();
        var color = ((SolidColorBrush)CreateBrush()).Color;
        var attributes = new DrawingAttributes
        {
            Color = color,
            Width = _brushSize.Value,
            Height = _brushSize.Value,
            FitToCurve = false,
            IgnorePressure = true
        };
        var points = _mode switch
        {
            ToolMode.Line => new List<Point> { start, end },
            ToolMode.Rectangle => RectanglePoints(start, end),
            ToolMode.Ellipse => EllipsePoints(start, end),
            ToolMode.Arrow => new List<Point> { start, end },
            _ => new List<Point>()
        };
        if (points.Count >= 2)
            _inkCanvas.Strokes.Add(new Stroke(new StylusPointCollection(points.Select(p => new StylusPoint(p.X, p.Y))), attributes));

        if (_mode == ToolMode.Arrow)
        {
            var a = ArrowPoint(end, start, 18, 0.55);
            var b = ArrowPoint(end, start, 18, -0.55);
            _inkCanvas.Strokes.Add(new Stroke(new StylusPointCollection(new[] { new StylusPoint(a.X, a.Y), new StylusPoint(end.X, end.Y), new StylusPoint(b.X, b.Y) }), attributes.Clone()));
        }
        _redo.Clear();
    }

    private static List<Point> RectanglePoints(Point a, Point b)
    {
        var left = Math.Min(a.X, b.X); var right = Math.Max(a.X, b.X);
        var top = Math.Min(a.Y, b.Y); var bottom = Math.Max(a.Y, b.Y);
        return new() { new(left, top), new(right, top), new(right, bottom), new(left, bottom), new(left, top) };
    }

    private static List<Point> EllipsePoints(Point a, Point b)
    {
        var cx = (a.X + b.X) / 2; var cy = (a.Y + b.Y) / 2;
        var rx = Math.Abs(b.X - a.X) / 2; var ry = Math.Abs(b.Y - a.Y) / 2;
        return Enumerable.Range(0, 49)
            .Select(i => new Point(cx + rx * Math.Cos(i * Math.PI * 2 / 48), cy + ry * Math.Sin(i * Math.PI * 2 / 48)))
            .ToList();
    }

    private SolidColorBrush CreateBrush()
    {
        Color color;
        try { color = (Color)ColorConverter.ConvertFromString(_color.Text.Trim())!; }
        catch { color = Colors.OrangeRed; }
        color.A = (byte)Math.Round(color.A * (_opacity.Value / 100.0));
        return new SolidColorBrush(color);
    }

    private void PushUndo()
    {
        _undo.Push(_inkCanvas.Strokes.Clone());
        _redo.Clear();
    }

    private void Undo()
    {
        if (_undo.Count == 0) return;
        _redo.Push(_inkCanvas.Strokes.Clone());
        RestoreStrokes(_undo.Pop());
    }

    private void Redo()
    {
        if (_redo.Count == 0) return;
        _undo.Push(_inkCanvas.Strokes.Clone());
        RestoreStrokes(_redo.Pop());
    }

    private void RestoreStrokes(StrokeCollection strokes)
    {
        _inkCanvas.Strokes.Clear();
        _inkCanvas.Strokes.Add(strokes);
    }

    private void ClearDrawing()
    {
        if (_inkCanvas.Strokes.Count == 0) return;
        PushUndo();
        _inkCanvas.Strokes.Clear();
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
        if (dialog.ShowDialog(this) != true) return;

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
            MessageBox.Show(this, $"Не удалось сохранить PNG:\n{ex.Message}", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private static BitmapImage? LoadBitmap(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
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
        catch { return null; }
    }
}
