using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Microsoft.Win32;
using MarfaWidgetDesigner.Models;
using MarfaWidgetDesigner.Services;

namespace MarfaWidgetDesigner;

public partial class MainWindow : Window
{
    // Layout values are Android dp. WPF Canvas uses 1/96-inch DIPs;
    // 1 dp therefore occupies 96/160 DIP in the physical-size preview.
    private const double PreviewDpToDip = 96.0 / 160.0;
    private double PreviewWidth => Math.Round(_layout.Width, MidpointRounding.AwayFromZero) * PreviewDpToDip;
    private double PreviewHeight => Math.Round(_layout.Height, MidpointRounding.AwayFromZero) * PreviewDpToDip;
    private WidgetLayout _layout = new();
    private WidgetElement? _selected;
    private bool _updatingInspector;
    private bool _syncingNumericControls;
    private bool _saving;
    private bool _dragging;
    private Point _dragOffset;
    private string? _currentFile;
    private double _zoom = 1.0;
    // Editor-only preview color. Deliberately kept outside WidgetLayout so it
    // never changes saved widget data or the Android export.
    private string _editorWorkspaceColor = "#FF111419";
    private double _deviceCornerRadiusDp;
    private string _deviceProfileLabel = "";
    private double _spectrumSaturation = 1;
    private double _spectrumBrightness = 1;
    private bool _updatingSpectrum;
    private readonly string _savedColorsPath = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MarfaWidgetDesigner", "saved-colors.json");
    private readonly List<string> _savedColors = new();


    public MainWindow()
    {
        InitializeComponent();
        ApplyEditorWorkspaceColor(_editorWorkspaceColor);
        ApplyCanvasSizeFromFields();
        DesignCanvas.MouseMove += DesignCanvas_MouseMove;
        DesignCanvas.MouseLeftButtonUp += DesignCanvas_MouseLeftButtonUp;
        ElementsList.ItemsSource = _layout.Elements;
        RefreshCanvas();
        UpdateInspector();
        LoadSavedColors();
        UpdateSpectrumColor();
        ColorSpectrum.ContextMenu = CreateSpectrumContextMenu();
    }

    private void New_Click(object sender, RoutedEventArgs e)
    {
        _layout = new WidgetLayout();
        _currentFile = null;
        _selected = null;
        ElementsList.ItemsSource = _layout.Elements;
        WidthBox.Text = _layout.Width.ToString(CultureInfo.InvariantCulture);
        HeightBox.Text = _layout.Height.ToString(CultureInfo.InvariantCulture);
        BackgroundBox.Text = _layout.BackgroundColor;
        SyncBackgroundOpacityFromColor();
        LoadColorRules();
        RefreshCanvas();
        UpdateInspector();
        StatusText.Text = "Создан новый макет";
    }

    private async void Open_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Filter = "Макет Marfa (*.json)|*.json|Все файлы (*.*)|*.*",
            DefaultExt = ".json"
        };
        if (dialog.ShowDialog() != true) return;
        try
        {
            _layout = await LayoutFileService.LoadAsync(dialog.FileName);
            foreach (var sparkline in _layout.Elements.Where(element => element.Type.Equals("sparkline", StringComparison.OrdinalIgnoreCase)))
                sparkline.ShowValue = false;
            _currentFile = dialog.FileName;
            _selected = null;
            ElementsList.ItemsSource = _layout.Elements;
            WidthBox.Text = _layout.Width.ToString(CultureInfo.InvariantCulture);
            HeightBox.Text = _layout.Height.ToString(CultureInfo.InvariantCulture);
            BackgroundBox.Text = _layout.BackgroundColor;
            SyncBackgroundOpacityFromColor();
            LoadColorRules();
            RefreshCanvas();
            UpdateInspector();
            StatusText.Text = $"Открыт: {System.IO.Path.GetFileName(_currentFile)}";
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Не удалось открыть макет:\n{ex.Message}", "Marfa Widget Designer",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ImportDeviceProfile_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Filter = "Профиль телефона Marfa (*.json)|*.json|Все файлы (*.*)|*.*",
            DefaultExt = ".json"
        };
        if (dialog.ShowDialog() != true) return;

        try
        {
            var profile = DeviceProfile.Load(dialog.FileName);
            _deviceCornerRadiusDp = profile.WidgetCornerRadiusDp ?? 0;
            _deviceProfileLabel = profile.DisplayName;

            // Prefer actual placed-widget bounds supplied by AppWidgetManager.
            // If no instance exists, fall back to provider minimum dimensions.
            var width = profile.WidgetSizing.RecommendedWidthDp > 0 ? profile.WidgetSizing.RecommendedWidthDp : profile.MinWidgetWidthDp;
            var height = profile.WidgetSizing.RecommendedHeightDp > 0 ? profile.WidgetSizing.RecommendedHeightDp : profile.MinWidgetHeightDp;
            if (width > 0 && height > 0)
            {
                _layout.Width = width;
                _layout.Height = height;
                WidthBox.Text = width.ToString(CultureInfo.InvariantCulture);
                HeightBox.Text = height.ToString(CultureInfo.InvariantCulture);
            }

            RefreshCanvas();
            UpdateInspector();
            var radiusText = profile.WidgetCornerRadiusDp.HasValue
                ? $"{profile.WidgetCornerRadiusDp.Value:0.#} dp"
                : "не предоставлен Android";
            var sizeText = width > 0 && height > 0 ? $"{width} × {height} dp" : "размер виджета не определён";
            var sizeSource = profile.WidgetSizing.HasPlacedWidgetInstances
                ? "размеры получены от размещённого виджета"
                : "использован базовый размер виджета (на рабочем столе экземпляр не найден)";
            var screenText = $"{profile.Screen.WidthPx} × {profile.Screen.HeightPx} px / {profile.Screen.WidthDp} × {profile.Screen.HeightDp} dp";
            StatusText.Text = $"Профиль: {_deviceProfileLabel} · {sizeText} · скругление {radiusText}";
            MessageBox.Show(
                $"Профиль устройства импортирован.\n\nУстройство: {_deviceProfileLabel}\nЭкран: {screenText}\nЛаунчер: {profile.LauncherPackage}\nРазмер для предпросмотра: {sizeText}\nИсточник размера: {sizeSource}\nСкругление: {radiusText}\n\nЕсли Android не сообщил скругление, маска лаунчера может отличаться.",
                "Профиль телефона", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Не удалось прочитать профиль телефона:\n{ex.Message}", "Профиль телефона",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void Save_Click(object sender, RoutedEventArgs e) =>
        await SaveLayoutAsync(chooseNewFile: false);

    private async void SaveAs_Click(object sender, RoutedEventArgs e) =>
        await SaveLayoutAsync(chooseNewFile: true);

    private async Task SaveLayoutAsync(bool chooseNewFile)
    {
        if (_saving) return;

        var targetFile = _currentFile;
        if (chooseNewFile || string.IsNullOrWhiteSpace(targetFile))
        {
            var dialog = new SaveFileDialog
            {
                Filter = "Макет Marfa (*.json)|*.json",
                DefaultExt = ".json",
                AddExtension = true,
                FileName = !string.IsNullOrWhiteSpace(_currentFile)
                    ? System.IO.Path.GetFileName(_currentFile)
                    : "widget-layout.json"
            };
            if (dialog.ShowDialog() != true) return;
            targetFile = dialog.FileName;
        }

        try
        {
            _saving = true;
            ValidateCurrentElementColorInputs();
            ValidateCurrentElementColorInputs();
            ApplyInspectorToSelected();
            ApplyCanvasSizeFromFields();
            ValidateColor(BackgroundBox.Text);
            _layout.BackgroundColor = BackgroundBox.Text.Trim();
            ApplyColorRules();
            await LayoutFileService.SaveAsync(targetFile!, _layout);
            _currentFile = targetFile;
            StatusText.Text = $"Сохранено: {System.IO.Path.GetFileName(_currentFile)}";
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Не удалось сохранить макет:\n{ex.Message}", "Marfa Widget Designer",
                MessageBoxButton.OK, MessageBoxImage.Error);
            StatusText.Text = "Ошибка сохранения: " + ex.Message;
        }
        finally
        {
            _saving = false;
        }
    }

    private async void ExportAndroid_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Filter = "Android widget layout (*.json)|*.json",
            DefaultExt = ".json",
            FileName = "android-widget-layout.json"
        };
        if (dialog.ShowDialog() != true) return;

        try
        {
            // Export the complete current canvas, including edits that are still
            // present only in the inspector and have not yet lost focus.
            ApplyInspectorToSelected();
            ApplyCanvasSizeFromFields();
            ValidateColor(BackgroundBox.Text);
            _layout.BackgroundColor = BackgroundBox.Text.Trim();
            ApplyColorRules();
            await AndroidLayoutExportService.ExportAsync(dialog.FileName, _layout);
            StatusText.Text = $"Android-макет целиком экспортирован: {System.IO.Path.GetFileName(dialog.FileName)}";
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Не удалось экспортировать Android-макет:\n{ex.Message}",
                "Marfa Widget Designer", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void AddName_Click(object sender, RoutedEventArgs e) =>
        AddElement("name", "Датчик температуры", 16, "#FFFFFFFF", "Bold", 0.08, 0.12);

    private void AddValue_Click(object sender, RoutedEventArgs e) =>
        AddElement("value", "23.5", 30, "#FF72B7FF", "Bold", 0.08, 0.38);

    private void AddUnit_Click(object sender, RoutedEventArgs e) =>
        AddElement("unit", "°C", 16, "#FFB8C0CC", "Normal", 0.55, 0.48);

    private void AddStatus_Click(object sender, RoutedEventArgs e) =>
        AddElement("status", "ONLINE", 12, "#FF62D69B", "Bold", 0.08, 0.78);

    private void AddUpdated_Click(object sender, RoutedEventArgs e) =>
        AddElement("updated", "Обновлено: 12:45", 10, "#FFBDBDBD", "Normal", 0.08, 0.88);

    private void AddLabel_Click(object sender, RoutedEventArgs e) =>
        AddElement("label", "Новая надпись", 14, "#FFFFFFFF", "Normal", 0.08, 0.62);

    private void AddRectangle_Click(object sender, RoutedEventArgs e) =>
        AddElement("rectangle", "Цветная область", 14, "#663B82F6", "Normal", 0.08, 0.18);

    private void AddFrame_Click(object sender, RoutedEventArgs e) =>
        AddElement("frame", "Рамка", 14, "#FF72A7FF", "Normal", 0.05, 0.12);

    private void AddArcGauge_Click(object sender, RoutedEventArgs e)
    {
        AddElement("arcGauge", "23.5", 22, "#FF42D7C7", "Bold", 0.32, 0.16);
        if (_selected == null) return;
        _selected.Width = 0.36;
        _selected.Height = 0.56;
        _selected.MinValue = 0;
        _selected.MaxValue = 100;
        _selected.SweepAngle = 220;
        UpdateInspector();
        RefreshCanvas();
    }

    private void AddLinearBar_Click(object sender, RoutedEventArgs e)
    {
        AddElement("linearBar", "48", 14, "#FF42D7C7", "Bold", 0.08, 0.68);
        if (_selected == null) return;
        _selected.Width = 0.82;
        _selected.Height = 0.14;
        _selected.MinValue = 0;
        _selected.MaxValue = 100;
        UpdateInspector();
        RefreshCanvas();
    }

    private void AddSparkline_Click(object sender, RoutedEventArgs e)
    {
        AddElement("sparkline", "23.5", 12, "#FF72B7FF", "Normal", 0.08, 0.62);
        if (_selected == null) return;
        _selected.Width = 0.82;
        _selected.Height = 0.25;
        _selected.HistoryPeriodMs = 86_400_000;
        _selected.ShowValue = false;
        UpdateInspector();
        RefreshCanvas();
    }

    private void AddImage_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Filter = "Изображения (*.png;*.jpg;*.jpeg;*.bmp;*.gif)|*.png;*.jpg;*.jpeg;*.bmp;*.gif|Все файлы (*.*)|*.*"
        };
        if (dialog.ShowDialog() != true) return;
        try
        {
            var data = ReadImageAsBase64(dialog.FileName);
            AddElement("image", System.IO.Path.GetFileName(dialog.FileName), 14, "#FFFFFFFF", "Normal", 0.1, 0.1);
            if (_selected == null) return;
            _selected.ImageData = data;
            _selected.ImageFit = "contain";
            _selected.Width = 0.38;
            _selected.Height = 0.38;
            UpdateInspector();
            RefreshCanvas();
            StatusText.Text = "Изображение добавлено в макет";
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Добавление изображения", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void ChooseImage_Click(object sender, RoutedEventArgs e)
    {
        if (_selected == null || !_selected.Type.Equals("image", StringComparison.OrdinalIgnoreCase)) return;
        var dialog = new OpenFileDialog
        {
            Filter = "Изображения (*.png;*.jpg;*.jpeg;*.bmp;*.gif)|*.png;*.jpg;*.jpeg;*.bmp;*.gif|Все файлы (*.*)|*.*"
        };
        if (dialog.ShowDialog() != true) return;
        try
        {
            _selected.ImageData = ReadImageAsBase64(dialog.FileName);
            _selected.Text = System.IO.Path.GetFileName(dialog.FileName);
            ElementsList.Items.Refresh();
            UpdateInspector();
            RefreshCanvas();
            StatusText.Text = "Изображение заменено";
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Замена изображения", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void RemoveImageBackground_Click(object sender, RoutedEventArgs e)
    {
        if (_selected == null || !_selected.Type.Equals("image", StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrWhiteSpace(_selected.ImageData)) return;
        try
        {
            var bytes = Convert.FromBase64String(_selected.ImageData);
            using var input = new MemoryStream(bytes);
            var source = new BitmapImage();
            source.BeginInit();
            source.CacheOption = BitmapCacheOption.OnLoad;
            source.StreamSource = input;
            source.EndInit();
            source.Freeze();
            var dialog = new BackgroundRemovalWindow(source) { Owner = this };
            if (dialog.ShowDialog() != true || dialog.Result == null) return;
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(dialog.Result));
            using var output = new MemoryStream();
            encoder.Save(output);
            if (output.Length > 1_048_576)
                throw new InvalidDataException("Обработанное PNG превышает 1 МБ. Уменьшите исходное изображение.");
            _selected.ImageData = Convert.ToBase64String(output.ToArray());
            UpdateInspector();
            RefreshCanvas();
            StatusText.Text = "Фон удалён; прозрачность сохранена в PNG";
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Удаление фона", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private static string ReadImageAsBase64(string path)
    {
        var source = File.ReadAllBytes(path);
        if (source.Length > 12 * 1024 * 1024)
            throw new InvalidDataException("Исходный файл изображения слишком большой (максимум 12 МБ).");
        var decoderStream = new MemoryStream(source);
        var decoder = BitmapDecoder.Create(decoderStream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
        var frame = decoder.Frames[0];
        var scale = Math.Min(1.0, 1024.0 / Math.Max(frame.PixelWidth, frame.PixelHeight));
        var decodeWidth = Math.Max(1, (int)Math.Round(frame.PixelWidth * scale));
        var decodeHeight = Math.Max(1, (int)Math.Round(frame.PixelHeight * scale));
        decoderStream.Dispose();
        var bitmap = new BitmapImage();
        using (var input = new MemoryStream(source))
        {
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.DecodePixelWidth = decodeWidth;
            bitmap.DecodePixelHeight = decodeHeight;
            bitmap.StreamSource = input;
            bitmap.EndInit();
            bitmap.Freeze();
        }
        // WPF PixelFormat has no HasAlpha property. Preserve transparency for
        // PNG/GIF/BMP inputs; JPEG inputs are already opaque and can be compacted.
        var extension = System.IO.Path.GetExtension(path);
        BitmapEncoder encoder = extension.Equals(".jpg", StringComparison.OrdinalIgnoreCase) ||
                                extension.Equals(".jpeg", StringComparison.OrdinalIgnoreCase)
            ? new JpegBitmapEncoder { QualityLevel = 88 }
            : new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var output = new MemoryStream();
        encoder.Save(output);
        if (output.Length > 1_048_576)
            throw new InvalidDataException("После обработки изображение должно занимать не более 1 МБ. Уменьшите его размер или выберите более лёгкий файл.");
        return Convert.ToBase64String(output.ToArray());
    }

    private void ImageFit_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_updatingInspector || _selected == null ||
            !_selected.Type.Equals("image", StringComparison.OrdinalIgnoreCase)) return;
        if (ImageFitComboBox.SelectedValue is string fit)
        {
            _selected.ImageFit = fit;
            RefreshCanvas();
        }
    }

    private void AddElement(string type, string text, double size, string color, string weight, double x, double y)
    {
        var element = new WidgetElement
        {
            Type = type, Text = text, FontSize = size, Color = color,
            FontWeight = weight, X = x, Y = y
        };
        _layout.Elements.Add(element);
        ElementsList.SelectedItem = element;
        RefreshCanvas();
        StatusText.Text = $"Добавлен элемент: {type}";
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (_selected == null) return;
        var removed = _selected;
        _layout.Elements.Remove(removed);
        _selected = null;
        ElementsList.SelectedItem = null;
        RefreshCanvas();
        UpdateInspector();
        StatusText.Text = "Элемент удалён";
    }

    private void Duplicate_Click(object sender, RoutedEventArgs e)
    {
        if (_selected == null) return;
        var copy = new WidgetElement
        {
            Type = _selected.Type,
            Text = _selected.Text,
            X = Math.Clamp(_selected.X + 0.04, 0, 0.98),
            Y = Math.Clamp(_selected.Y + 0.04, 0, 0.98),
            FontSize = _selected.FontSize,
            Color = _selected.Color,
            FontWeight = _selected.FontWeight,
            Opacity = _selected.Opacity,
            Alignment = _selected.Alignment,
            Width = _selected.Width,
            Height = _selected.Height,
            StrokeWidth = _selected.StrokeWidth,
            Filled = _selected.Filled,
            IsVisible = _selected.IsVisible,
            MinValue = _selected.MinValue,
            MaxValue = _selected.MaxValue,
            SweepAngle = _selected.SweepAngle,
            HistoryPeriodMs = _selected.HistoryPeriodMs,
            Direction = _selected.Direction,
            ShowValue = _selected.ShowValue,
            ImageData = _selected.ImageData,
            ImageFit = _selected.ImageFit
        };
        _layout.Elements.Add(copy);
        ElementsList.SelectedItem = copy;
        RefreshCanvas();
        UpdateInspector();
        StatusText.Text = "Элемент дублирован";
    }

    private void ZoomIn_Click(object sender, RoutedEventArgs e) => SetZoom(_zoom + 0.1);

    private void ZoomOut_Click(object sender, RoutedEventArgs e) => SetZoom(_zoom - 0.1);

    private void ZoomReset_Click(object sender, RoutedEventArgs e) => SetZoom(1.0);

    private void SetZoom(double value)
    {
        _zoom = Math.Clamp(Math.Round(value, 2), 0.5, 2.0);
        DesignCanvas.LayoutTransform = new ScaleTransform(_zoom, _zoom);
        ZoomLabel.Text = $"{_zoom:P0}";
    }

    private void ElementsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _selected = ElementsList.SelectedItem as WidgetElement;
        UpdateInspector();
        RefreshCanvas();
    }

    private void CanvasSize_Changed(object sender, TextChangedEventArgs e)
    {
        // XAML assigns the initial Text values before all named controls exist.
        // Ignore those initialization events; the constructor applies the
        // completed initial values immediately after InitializeComponent().
        if (!IsLoaded) return;
        ApplyCanvasSizeFromFields();
    }

    private void ApplyCanvasSizeFromFields()
    {
        if (!double.TryParse(WidthBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var w)
            || !double.TryParse(HeightBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var h)) return;
        if (w < 80 || w > 1000 || h < 60 || h > 1000) return;
        _layout.Width = w;
        _layout.Height = h;
        if (!_syncingNumericControls)
        {
            _syncingNumericControls = true;
            CanvasWidthSlider.Value = w;
            CanvasHeightSlider.Value = h;
            _syncingNumericControls = false;
        }
        RefreshCanvas();
    }

    private void ElementProperty_Changed(object sender, TextChangedEventArgs e)
    {
        if (_updatingInspector || _syncingNumericControls) return;
        ApplyInspectorToSelected();
        SyncElementSlidersFromFields();
    }

    private void NumericSlider_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsLoaded || _updatingInspector || _syncingNumericControls || sender is not Slider slider) return;
        var value = slider.Value.ToString("0.###", CultureInfo.InvariantCulture);
        _syncingNumericControls = true;
        switch (slider.Name)
        {
            case "CanvasWidthSlider": WidthBox.Text = value; break;
            case "CanvasHeightSlider": HeightBox.Text = value; break;
            case "FontSizeSlider": FontSizeBox.Text = value; break;
            case "OpacitySlider": OpacityBox.Text = value; break;
            case "ElementWidthSlider": ElementWidthBox.Text = value; break;
            case "ElementHeightSlider": ElementHeightBox.Text = value; break;
            case "StrokeWidthSlider": StrokeWidthBox.Text = value; break;
            case "XSlider": XBox.Text = value; break;
            case "YSlider": YBox.Text = value; break;
            case "Threshold1Slider": Threshold1Box.Text = value; break;
            case "Threshold2Slider": Threshold2Box.Text = value; break;
        }
        _syncingNumericControls = false;

        if (slider.Name is "CanvasWidthSlider" or "CanvasHeightSlider")
            ApplyCanvasSizeFromFields();
        else if (slider.Name is "Threshold1Slider" or "Threshold2Slider")
            TryApplyColorRulesFromControls();
        else
            ApplyInspectorToSelected();
    }

    private void SyncElementSlidersFromFields()
    {
        if (_selected == null) return;
        _syncingNumericControls = true;
        SetSliderFromText(FontSizeSlider, FontSizeBox.Text);
        SetSliderFromText(OpacitySlider, OpacityBox.Text);
        SetSliderFromText(ElementWidthSlider, ElementWidthBox.Text);
        SetSliderFromText(ElementHeightSlider, ElementHeightBox.Text);
        SetSliderFromText(StrokeWidthSlider, StrokeWidthBox.Text);
        SetSliderFromText(XSlider, XBox.Text);
        SetSliderFromText(YSlider, YBox.Text);
        _syncingNumericControls = false;
    }

    private static void SetSliderFromText(Slider slider, string value)
    {
        if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
            slider.Value = Math.Clamp(number, slider.Minimum, slider.Maximum);
    }

    private void ThresholdBox_Changed(object sender, TextChangedEventArgs e)
    {
        // Threshold Text values are assigned by XAML before the sliders are created.
        // Ignore these initial events; the XAML slider defaults already match the
        // initial threshold values and later user edits run after the window loads.
        if (!IsLoaded || _updatingInspector || _syncingNumericControls) return;
        _syncingNumericControls = true;
        SetSliderFromText(Threshold1Slider, Threshold1Box.Text);
        SetSliderFromText(Threshold2Slider, Threshold2Box.Text);
        _syncingNumericControls = false;
        TryApplyColorRulesFromControls();
    }

    private void TryApplyColorRulesFromControls()
    {
        try { ApplyColorRules(); }
        catch (InvalidDataException) { /* Keep the current valid rule until both values are valid. */ }
    }

    private void ApplyInspectorToSelected()
    {
        if (_updatingInspector || _selected == null) return;
        if (double.TryParse(FontSizeBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var size))
            _selected.FontSize = Math.Clamp(size, 6, 96);
        if (double.TryParse(OpacityBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var opacity))
            _selected.Opacity = Math.Clamp(opacity, 0, 1);
        if (double.TryParse(XBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var x))
            _selected.X = Math.Clamp(x, 0, 1);
        if (double.TryParse(YBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var y))
            _selected.Y = Math.Clamp(y, 0, 1);
        _selected.Text = ElementTextBox.Text;
        _selected.Color = ColorBox.Text;
        _selected.FontWeight = WeightBox.Text;
        _selected.Alignment = AlignmentBox.Text;
        if (double.TryParse(ElementWidthBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var elementWidth))
            _selected.Width = Math.Clamp(elementWidth, 0.02, 1);
        if (double.TryParse(ElementHeightBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var elementHeight))
            _selected.Height = Math.Clamp(elementHeight, 0.02, 1);
        if (double.TryParse(StrokeWidthBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var strokeWidth))
            _selected.StrokeWidth = Math.Clamp(strokeWidth, 0.5, 24);
        if (double.TryParse(MinValueBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var minValue))
            _selected.MinValue = minValue;
        if (double.TryParse(MaxValueBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var maxValue))
            _selected.MaxValue = maxValue;
        if (double.TryParse(SweepAngleBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var sweepAngle))
            _selected.SweepAngle = Math.Clamp(sweepAngle, 90, 360);
        if (long.TryParse(HistoryPeriodBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var historyPeriod))
            _selected.HistoryPeriodMs = Math.Clamp(historyPeriod, 60_000L, 2_592_000_000L);
        _selected.Direction = DirectionBox.Text.Equals("vertical", StringComparison.OrdinalIgnoreCase)
            ? "vertical" : "horizontal";
        _selected.UseOwnColors = ElementUseOwnColorsCheckBox.IsChecked == true;
        if (_selected.UseOwnColors &&
            double.TryParse(ElementThreshold1Box.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var ownFirst) &&
            double.TryParse(ElementThreshold2Box.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var ownSecond) &&
            double.IsFinite(ownFirst) && double.IsFinite(ownSecond) && ownFirst < ownSecond &&
            IsValidColor(ElementBelowColorBox.Text) &&
            IsValidColor(ElementThreshold1ColorBox.Text) &&
            IsValidColor(ElementThreshold2ColorBox.Text))
        {
            _selected.BelowColor = ElementBelowColorBox.Text.Trim();
            _selected.ElementThreshold1 = ownFirst;
            _selected.ElementThreshold1Color = ElementThreshold1ColorBox.Text.Trim();
            _selected.ElementThreshold2 = ownSecond;
            _selected.ElementThreshold2Color = ElementThreshold2ColorBox.Text.Trim();
        }
        if (bool.TryParse(ShowValueBox.Text, out var showValue))
            _selected.ShowValue = _selected.Type.Equals("sparkline", StringComparison.OrdinalIgnoreCase) ? false : showValue;
        RefreshCanvas();
    }

    private void ElementToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_updatingInspector || _selected == null) return;
        _selected.IsVisible = IsVisibleCheckBox.IsChecked == true;
        _selected.Filled = FilledCheckBox.IsChecked == true;
        RefreshCanvas();
    }

    private ContextMenu CreateSpectrumContextMenu()
    {
        var menu = new ContextMenu();
        var save = new MenuItem { Header = "Сохранить цвет" };
        save.Click += (_, _) => SaveCurrentSpectrumColor();
        menu.Items.Add(save);
        return menu;
    }

    private void HueSlider_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_updatingSpectrum && ColorSpectrum != null) UpdateSpectrumColor();
    }

    private void ColorSpectrum_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        UpdateSpectrumPoint(e.GetPosition(ColorSpectrum));
        ColorSpectrum.CaptureMouse();
        e.Handled = true;
    }

    private void ColorSpectrum_MouseMove(object sender, MouseEventArgs e)
    {
        if (ColorSpectrum.IsMouseCaptured && e.LeftButton == MouseButtonState.Pressed)
            UpdateSpectrumPoint(e.GetPosition(ColorSpectrum));
    }

    private void ColorSpectrum_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        UpdateSpectrumPoint(e.GetPosition(ColorSpectrum));
        if (ColorSpectrum.ContextMenu is ContextMenu menu)
        {
            menu.PlacementTarget = ColorSpectrum;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
            menu.IsOpen = true;
        }
        e.Handled = true;
    }

    private void ColorSpectrum_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (ColorSpectrum.IsMouseCaptured) ColorSpectrum.ReleaseMouseCapture();
    }

    private void UpdateSpectrumPoint(Point point)
    {
        _spectrumSaturation = Math.Clamp(point.X / Math.Max(1, ColorSpectrum.ActualWidth), 0, 1);
        _spectrumBrightness = 1 - Math.Clamp(point.Y / Math.Max(1, ColorSpectrum.ActualHeight), 0, 1);
        SpectrumMarker.Margin = new Thickness(
            Math.Clamp(point.X - 6, 0, Math.Max(0, ColorSpectrum.ActualWidth - 12)),
            Math.Clamp(point.Y - 6, 0, Math.Max(0, ColorSpectrum.ActualHeight - 12)), 0, 0);
        UpdateSpectrumColor();
    }

    private void UpdateSpectrumColor()
    {
        if (ColorSpectrum == null || HueSlider == null) return;
        var hue = HueSlider.Value;
        var rgb = HsvToColor(hue, _spectrumSaturation, _spectrumBrightness);
        var color = rgb.ToString();
        SelectedColorPreview.Background = new SolidColorBrush(rgb);
        SelectedColorHex.Text = color;
        if (ColorSpectrum.Children.Count > 0 && ColorSpectrum.Children[0] is Border hueLayer)
            hueLayer.Background = new SolidColorBrush(HsvToColor(hue, 1, 1));
    }

    private static Color HsvToColor(double hue, double saturation, double value)
    {
        var chroma = value * saturation;
        var h = ((hue % 360) + 360) % 360 / 60;
        var x = chroma * (1 - Math.Abs(h % 2 - 1));
        var (r, g, b) = h switch
        {
            < 1 => (chroma, x, 0d), < 2 => (x, chroma, 0d), < 3 => (0d, chroma, x),
            < 4 => (0d, x, chroma), < 5 => (x, 0d, chroma), _ => (chroma, 0d, x)
        };
        var m = value - chroma;
        return Color.FromRgb((byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255), (byte)Math.Round((b + m) * 255));
    }

    private void SelectedColorHex_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        ApplySelectedPaletteColor();
        e.Handled = true;
    }

    private void ApplySelectedPaletteColor_Click(object sender, RoutedEventArgs e) => ApplySelectedPaletteColor();

    private void ApplySelectedPaletteColor()
    {
        try
        {
            ValidateColor(SelectedColorHex.Text);
            var color = ColorConverter.ConvertFromString(SelectedColorHex.Text.Trim()) is Color parsed
                ? parsed.ToString() : SelectedColorHex.Text.Trim();
            if (_selected == null)
            {
                StatusText.Text = "Сначала выберите элемент макета";
                return;
            }
            ColorBox.Text = color;
            _selected.Color = color;
            RefreshCanvas();
            StatusText.Text = $"Цвет элемента изменён: {color}";
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Цвет", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void SaveCurrentSpectrumColor()
    {
        try
        {
            ValidateColor(SelectedColorHex.Text);
            var color = SelectedColorHex.Text.Trim().ToUpperInvariant();
            if (!_savedColors.Contains(color, StringComparer.OrdinalIgnoreCase))
                _savedColors.Insert(0, color);
            PersistSavedColors();
            RenderSavedColors();
            StatusText.Text = $"Цвет {color} сохранён в палитре";
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Сохранение цвета", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void LoadSavedColors()
    {
        try
        {
            if (File.Exists(_savedColorsPath))
            {
                var loaded = System.Text.Json.JsonSerializer.Deserialize<List<string>>(File.ReadAllText(_savedColorsPath));
                if (loaded != null) _savedColors.AddRange(loaded.Where(IsValidColorString).Distinct(StringComparer.OrdinalIgnoreCase));
            }
        }
        catch { /* Keep the editor usable if the saved palette file is damaged. */ }
        RenderSavedColors();
    }

    private static bool IsValidColorString(string value)
    {
        try { ValidateColor(value); return true; }
        catch { return false; }
    }

    private void PersistSavedColors()
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(_savedColorsPath)!);
        File.WriteAllText(_savedColorsPath, System.Text.Json.JsonSerializer.Serialize(_savedColors));
    }

    private void RenderSavedColors()
    {
        if (SavedColorsPanel == null) return;
        SavedColorsPanel.Children.Clear();
        foreach (var color in _savedColors)
        {
            var swatch = new Button
            {
                Width = 30, Height = 30, Margin = new Thickness(3),
                Background = CreateBrush(color, Colors.Transparent),
                BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1),
                ToolTip = color, Tag = color
            };
            swatch.Click += (_, _) => SelectSavedColor(color);
            var remove = new MenuItem { Header = "Удалить из сохранённых" };
            remove.Click += (_, _) => { _savedColors.Remove(color); PersistSavedColors(); RenderSavedColors(); };
            var context = new ContextMenu();
            context.Items.Add(remove);
            swatch.ContextMenu = context;
            SavedColorsPanel.Children.Add(swatch);
        }
    }

    private void SelectSavedColor(string color)
    {
        SelectedColorHex.Text = color;
        try
        {
            var parsed = (Color)ColorConverter.ConvertFromString(color);
            SelectedColorPreview.Background = new SolidColorBrush(parsed);
            if (_selected != null) ApplySelectedPaletteColor();
            else StatusText.Text = $"Выбран сохранённый цвет {color}; выберите элемент и нажмите «Применить».";
        }
        catch { }
    }

    private void ApplyProperties_Click(object sender, RoutedEventArgs e)
    {
        ApplyInspectorToSelected();
        StatusText.Text = "Свойства применены";
    }

    private void BringForward_Click(object sender, RoutedEventArgs e)
    {
        if (_selected == null) return;
        var index = _layout.Elements.IndexOf(_selected);
        if (index < 0 || index >= _layout.Elements.Count - 1) return;
        _layout.Elements.Move(index, index + 1);
        RefreshCanvas();
        StatusText.Text = "Элемент перемещён на передний план";
    }

    private void SendBackward_Click(object sender, RoutedEventArgs e)
    {
        if (_selected == null) return;
        var index = _layout.Elements.IndexOf(_selected);
        if (index <= 0) return;
        _layout.Elements.Move(index, index - 1);
        RefreshCanvas();
        StatusText.Text = "Элемент перемещён на задний план";
    }

    private void ApplyBackground_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            ValidateColor(BackgroundBox.Text);
            _layout.BackgroundColor = BackgroundBox.Text.Trim();
            SyncBackgroundOpacityFromColor();
            RefreshCanvas();
            StatusText.Text = "Цвет фона применён";
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Цвет фона", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void BackgroundTransparent_Click(object sender, RoutedEventArgs e) =>
        SetBackgroundColor("#00000000");

    private void BackgroundDark_Click(object sender, RoutedEventArgs e) =>
        SetBackgroundColor("#FF252B34");

    private void BackgroundBlue_Click(object sender, RoutedEventArgs e) =>
        SetBackgroundColor("#FF174A78");

    private void BackgroundGreen_Click(object sender, RoutedEventArgs e) =>
        SetBackgroundColor("#FF236B3A");

    private void BackgroundRed_Click(object sender, RoutedEventArgs e) =>
        SetBackgroundColor("#FF7A3038");

    private void BackgroundOpacity_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsLoaded || _updatingInspector || string.IsNullOrWhiteSpace(BackgroundBox.Text)) return;
        try
        {
            var color = (Color)ColorConverter.ConvertFromString(BackgroundBox.Text.Trim())!;
            var alpha = (byte)Math.Round(Math.Clamp(e.NewValue, 0, 1) * 255);
            color.A = alpha;
            var value = color.ToString();
            BackgroundBox.Text = value;
            BackgroundOpacityValue.Text = e.NewValue.ToString("0.00", CultureInfo.InvariantCulture);
            _layout.BackgroundColor = value;
            RefreshCanvas();
        }
        catch { /* Invalid text is reported when the user applies the background. */ }
    }

    private void SyncBackgroundOpacityFromColor()
    {
        try
        {
            var color = (Color)ColorConverter.ConvertFromString(_layout.BackgroundColor)!;
            _updatingInspector = true;
            BackgroundOpacitySlider.Value = color.A / 255.0;
            BackgroundOpacityValue.Text = BackgroundOpacitySlider.Value.ToString("0.00", CultureInfo.InvariantCulture);
            _updatingInspector = false;
        }
        catch { _updatingInspector = false; }
    }

    private void SetBackgroundColor(string color)
    {
        BackgroundBox.Text = color;
        _layout.BackgroundColor = color;
        SyncBackgroundOpacityFromColor();
        RefreshCanvas();
        StatusText.Text = color == "#00000000" ? "Прозрачный фон применён" : "Цвет фона применён";
    }

    private void ApplyColorRules_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            ApplyColorRules();
            StatusText.Text = "Правила изменения цвета применены";
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Цветовые правила", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void LoadColorRules()
    {
        if (BelowValueColorBox == null) return;
        BelowValueColorBox.Text = _layout.BelowValueColor;
        Threshold1Box.Text = _layout.Threshold1.ToString(CultureInfo.InvariantCulture);
        Threshold1ColorBox.Text = _layout.Threshold1Color;
        Threshold2Box.Text = _layout.Threshold2.ToString(CultureInfo.InvariantCulture);
        Threshold2ColorBox.Text = _layout.Threshold2Color;
        _syncingNumericControls = true;
        Threshold1Slider.Value = Math.Clamp(_layout.Threshold1, Threshold1Slider.Minimum, Threshold1Slider.Maximum);
        Threshold2Slider.Value = Math.Clamp(_layout.Threshold2, Threshold2Slider.Minimum, Threshold2Slider.Maximum);
        _syncingNumericControls = false;
    }

    private void ApplyColorRules()
    {
        if (!double.TryParse(Threshold1Box.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var first) ||
            !double.TryParse(Threshold2Box.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var second) ||
            first >= second)
            throw new InvalidDataException("Пороги должны быть числами, первый порог должен быть меньше второго.");

        ValidateColor(BelowValueColorBox.Text);
        ValidateColor(Threshold1ColorBox.Text);
        ValidateColor(Threshold2ColorBox.Text);
        _layout.BelowValueColor = BelowValueColorBox.Text.Trim();
        _layout.Threshold1 = first;
        _layout.Threshold1Color = Threshold1ColorBox.Text.Trim();
        _layout.Threshold2 = second;
        _layout.Threshold2Color = Threshold2ColorBox.Text.Trim();
    }

    private void ValidateCurrentElementColorInputs()
    {
        if (_selected == null || ElementUseOwnColorsCheckBox.IsChecked != true) return;
        if (!double.TryParse(ElementThreshold1Box.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var first) ||
            !double.TryParse(ElementThreshold2Box.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var second) ||
            !double.IsFinite(first) || !double.IsFinite(second) || first >= second)
            throw new InvalidDataException("Пороги выбранного элемента должны быть числами, первый должен быть меньше второго.");
        ValidateColor(ElementBelowColorBox.Text);
        ValidateColor(ElementThreshold1ColorBox.Text);
        ValidateColor(ElementThreshold2ColorBox.Text);
    }

    private void ElementOwnColors_Changed(object sender, RoutedEventArgs e)
    {
        if (!_updatingInspector && _selected != null)
            ApplyInspectorToSelected();
    }

    private static bool IsValidColor(string value)
    {
        try
        {
            _ = ColorConverter.ConvertFromString(value);
            return true;
        }
        catch { return false; }
    }

    private static void ValidateColor(string value)
    {
        try
        {
            _ = ColorConverter.ConvertFromString(value)
                ?? throw new FormatException();
        }
        catch
        {
            throw new InvalidDataException($"Неверный цвет «{value}». Используйте #AARRGGBB или #RRGGBB.");
        }
    }

    private void UpdateInspector()
    {
        if (DeleteElementButton != null) DeleteElementButton.IsEnabled = _selected != null;
        if (DuplicateElementButton != null) DuplicateElementButton.IsEnabled = _selected != null;
        _updatingInspector = true;
        var item = _selected;
        TypeBox.Text = item?.Type ?? "";
        ElementTextBox.Text = item?.Text ?? "";
        FontSizeBox.Text = item?.FontSize.ToString(CultureInfo.InvariantCulture) ?? "";
        ColorBox.Text = item?.Color ?? "";
        WeightBox.Text = item?.FontWeight ?? "";
        OpacityBox.Text = item?.Opacity.ToString(CultureInfo.InvariantCulture) ?? "";
        AlignmentBox.Text = item?.Alignment ?? "";
        XBox.Text = item?.X.ToString("0.###", CultureInfo.InvariantCulture) ?? "";
        YBox.Text = item?.Y.ToString("0.###", CultureInfo.InvariantCulture) ?? "";
        ElementWidthBox.Text = item?.Width.ToString("0.###", CultureInfo.InvariantCulture) ?? "";
        ElementHeightBox.Text = item?.Height.ToString("0.###", CultureInfo.InvariantCulture) ?? "";
        StrokeWidthBox.Text = item?.StrokeWidth.ToString("0.###", CultureInfo.InvariantCulture) ?? "";
        MinValueBox.Text = item?.MinValue.ToString(CultureInfo.InvariantCulture) ?? "0";
        MaxValueBox.Text = item?.MaxValue.ToString(CultureInfo.InvariantCulture) ?? "100";
        SweepAngleBox.Text = item?.SweepAngle.ToString(CultureInfo.InvariantCulture) ?? "220";
        HistoryPeriodBox.Text = item?.HistoryPeriodMs.ToString(CultureInfo.InvariantCulture) ?? "3600000";
        DirectionBox.Text = item?.Direction ?? "horizontal";
        var isSparkline = item?.Type.Equals("sparkline", StringComparison.OrdinalIgnoreCase) == true;
        ShowValueBox.Text = isSparkline ? "false" : item?.ShowValue.ToString().ToLowerInvariant() ?? "true";
        ShowValueBox.IsEnabled = item != null && !isSparkline;
        ElementUseOwnColorsCheckBox.IsChecked = item?.UseOwnColors ?? false;
        ElementUseOwnColorsCheckBox.IsEnabled = item != null;
        ElementBelowColorBox.Text = item?.BelowColor ?? "#FF1976D2";
        ElementThreshold1Box.Text = item?.ElementThreshold1.ToString(CultureInfo.InvariantCulture) ?? "18";
        ElementThreshold1ColorBox.Text = item?.ElementThreshold1Color ?? "#FF2E7D32";
        ElementThreshold2Box.Text = item?.ElementThreshold2.ToString(CultureInfo.InvariantCulture) ?? "25";
        ElementThreshold2ColorBox.Text = item?.ElementThreshold2Color ?? "#FFD32F2F";
        foreach (var control in new System.Windows.Controls.Control[] {
            ElementBelowColorBox, ElementThreshold1Box, ElementThreshold1ColorBox,
            ElementThreshold2Box, ElementThreshold2ColorBox })
            control.IsEnabled = item != null;
        IsVisibleCheckBox.IsChecked = item?.IsVisible ?? false;
        FilledCheckBox.IsChecked = item?.Filled ?? false;
        IsVisibleCheckBox.IsEnabled = item != null;
        FilledCheckBox.IsEnabled = item?.Type.Equals("frame", StringComparison.OrdinalIgnoreCase) == true;
        var isImage = item?.Type.Equals("image", StringComparison.OrdinalIgnoreCase) == true;
        ChooseImageButton.IsEnabled = isImage;
        RemoveImageBackgroundButton.IsEnabled = isImage && !string.IsNullOrWhiteSpace(item?.ImageData);
        ImageFitComboBox.IsEnabled = isImage;
        ImageFitComboBox.SelectedValue = item?.ImageFit ?? "contain";
        if (item != null)
        {
            SetSliderFromText(FontSizeSlider, FontSizeBox.Text);
            SetSliderFromText(OpacitySlider, OpacityBox.Text);
            SetSliderFromText(ElementWidthSlider, ElementWidthBox.Text);
            SetSliderFromText(ElementHeightSlider, ElementHeightBox.Text);
            SetSliderFromText(StrokeWidthSlider, StrokeWidthBox.Text);
            SetSliderFromText(XSlider, XBox.Text);
            SetSliderFromText(YSlider, YBox.Text);
        }
        else
        {
            FontSizeSlider.Value = 24;
            OpacitySlider.Value = 1;
            ElementWidthSlider.Value = 0.35;
            ElementHeightSlider.Value = 0.22;
            StrokeWidthSlider.Value = 2;
            XSlider.Value = 0;
            YSlider.Value = 0;
        }
        _updatingInspector = false;
    }

    private void EditorWorkspacePreset_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (EditorWorkspacePresetComboBox?.SelectedItem is not ComboBoxItem item ||
            item.Tag is not string color)
            return;

        EditorWorkspaceColorBox.Text = color;
        ApplyEditorWorkspaceColor(color);
    }

    private void ApplyEditorWorkspaceColor_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            ValidateColor(EditorWorkspaceColorBox.Text);
            ApplyEditorWorkspaceColor(EditorWorkspaceColorBox.Text.Trim());
            StatusText.Text = "Цвет области вокруг макета изменён";
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Рабочая область редактора",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void ApplyEditorWorkspaceColor(string color)
    {
        _editorWorkspaceColor = color;
        var workspaceBrush = CreateBrush(_editorWorkspaceColor, Color.FromRgb(17, 20, 25));
        if (EditorWorkspaceScrollViewer != null)
            EditorWorkspaceScrollViewer.Background = workspaceBrush;

        // The same editor-only layer sits behind the widget surface, so it is
        // visible through transparent parts of the layout. It is not part of
        // WidgetLayout and is never included in Android export.
        if (WidgetFrame != null)
            WidgetFrame.Background = workspaceBrush;
    }

    private void RefreshCanvas()
    {
        if (DesignCanvas == null) return;
        var canvasWidth = PreviewWidth;
        var canvasHeight = PreviewHeight;
        DesignCanvas.Width = canvasWidth;
        DesignCanvas.Height = canvasHeight;
        var cornerRadius = Math.Max(0, _deviceCornerRadiusDp) * PreviewDpToDip;
        DesignCanvas.Clip = cornerRadius > 0
            ? new RectangleGeometry(new Rect(0, 0, canvasWidth, canvasHeight), cornerRadius, cornerRadius)
            : null;
        if (WidgetFrame != null)
        {
            WidgetFrame.Width = canvasWidth + 4;
            WidgetFrame.Height = canvasHeight + 4;
            WidgetFrame.CornerRadius = new CornerRadius(cornerRadius);
            WidgetFrame.ClipToBounds = true;
        }
        DesignCanvas.Background = CreateBrush(_layout.BackgroundColor, Color.FromRgb(37, 43, 52));
        DesignCanvas.Children.Clear();

        foreach (var item in _layout.Elements)
        {
            if (!item.IsVisible) continue;
            var isShape = item.Type.Equals("rectangle", StringComparison.OrdinalIgnoreCase)
                || item.Type.Equals("frame", StringComparison.OrdinalIgnoreCase);
            var isVisual = item.Type.Equals("arcGauge", StringComparison.OrdinalIgnoreCase)
                || item.Type.Equals("linearBar", StringComparison.OrdinalIgnoreCase)
                || item.Type.Equals("sparkline", StringComparison.OrdinalIgnoreCase);
            var isImage = item.Type.Equals("image", StringComparison.OrdinalIgnoreCase);

            FrameworkElement child;
            if (isImage)
            {
                var source = CreateImageSource(item.ImageData);
                child = source == null
                    ? new Border { Background = new SolidColorBrush(Color.FromRgb(55, 62, 74)), Child = new TextBlock { Text = "Изображение", Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } }
                    : new Image { Source = source, Stretch = ParseImageStretch(item.ImageFit), Opacity = Math.Clamp(item.Opacity, 0, 1) };
            }
            else if (isShape)
            {
                child = new Border
                {
                    Background = item.Type.Equals("rectangle", StringComparison.OrdinalIgnoreCase) ||
                        (item.Type.Equals("frame", StringComparison.OrdinalIgnoreCase) && item.Filled)
                        ? CreateBrush(item.Color, Colors.Transparent) : Brushes.Transparent,
                    BorderBrush = CreateBrush(item.Color, Colors.White),
                    BorderThickness = new Thickness(item.Type.Equals("frame", StringComparison.OrdinalIgnoreCase)
                        ? Math.Clamp(item.StrokeWidth, 0.5, 24) * PreviewDpToDip : 0),
                    Opacity = Math.Clamp(item.Opacity, 0, 1)
                };
            }
            else if (isVisual)
            {
                child = CreateVisualPreview(item);
            }
            else
            {
                child = new TextBlock
                {
                    Text = item.Text,
                    FontSize = Math.Clamp(Math.Round(item.FontSize), 8, 96) * PreviewDpToDip,
                    FontWeight = string.Equals(item.FontWeight, "Bold", StringComparison.OrdinalIgnoreCase)
                        ? FontWeights.Bold : FontWeights.Normal,
                    Foreground = CreateBrush(item.Color, Colors.White),
                    Opacity = Math.Clamp(item.Opacity, 0, 1),
                    TextAlignment = ParseAlignment(item.Alignment),
                    Padding = new Thickness(0),
                    TextWrapping = TextWrapping.NoWrap,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Width = Math.Max(1, canvasWidth - item.X * canvasWidth - 3 * PreviewDpToDip),
                    MaxWidth = Math.Max(1, canvasWidth - item.X * canvasWidth - 3 * PreviewDpToDip)
                };
            }

            var visual = new Border
            {
                Width = isShape || isVisual || isImage ? Math.Max(1, item.Width * canvasWidth) : double.NaN,
                Height = isShape || isVisual || isImage ? Math.Max(1, item.Height * canvasHeight) : double.NaN,
                Child = child,
                BorderBrush = item == _selected ? Brushes.DeepSkyBlue : Brushes.Transparent,
                BorderThickness = new Thickness(item == _selected ? 1.5 : 0),
                Background = item == _selected ? new SolidColorBrush(Color.FromArgb(35, 70, 150, 255)) : Brushes.Transparent,
                Cursor = Cursors.SizeAll,
                Tag = item
            };
            visual.MouseLeftButtonDown += Element_MouseLeftButtonDown;
            Canvas.SetLeft(visual, item.X * canvasWidth);
            Canvas.SetTop(visual, item.Y * canvasHeight);
            DesignCanvas.Children.Add(visual);
        }
    }

    private static BitmapImage? CreateImageSource(string? imageData)
    {
        if (string.IsNullOrWhiteSpace(imageData)) return null;
        try
        {
            var bytes = Convert.FromBase64String(imageData);
            using var stream = new MemoryStream(bytes);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = 1024;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch { return null; }
    }

    private static Stretch ParseImageStretch(string? fit) => fit?.ToLowerInvariant() switch
    {
        "cover" => Stretch.UniformToFill,
        "stretch" => Stretch.Fill,
        _ => Stretch.Uniform
    };

    private FrameworkElement CreateVisualPreview(WidgetElement item)
    {
        var width = Math.Max(1, item.Width * PreviewWidth);
        var height = Math.Max(1, item.Height * PreviewHeight);
        var host = new Grid { Width = width, Height = height, ClipToBounds = true };
        var brush = CreateBrush(item.Color, Colors.DeepSkyBlue);
        var stroke = Math.Clamp(item.StrokeWidth, 0.5, 24) * PreviewDpToDip;
        var fraction = 0.5;
        if (double.TryParse(item.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            && double.IsFinite(value) && item.MaxValue > item.MinValue)
            fraction = Math.Clamp((value - item.MinValue) / (item.MaxValue - item.MinValue), 0, 1);

        if (item.Type.Equals("arcGauge", StringComparison.OrdinalIgnoreCase))
        {
            var sweep = Math.Clamp(item.SweepAngle, 90, 360);
            host.Children.Add(new Polyline
            {
                Points = BuildArcPoints(width, height, sweep, 1, stroke / 2),
                Stroke = brush,
                StrokeThickness = stroke,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                Opacity = Math.Clamp(item.Opacity, 0, 1) * 0.22
            });
            host.Children.Add(new Polyline
            {
                Points = BuildArcPoints(width, height, sweep, fraction, stroke / 2),
                Stroke = brush,
                StrokeThickness = stroke,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                Opacity = Math.Clamp(item.Opacity, 0, 1)
            });
        }
        else if (item.Type.Equals("linearBar", StringComparison.OrdinalIgnoreCase))
        {
            host.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(55, 180, 190, 205)),
                CornerRadius = new CornerRadius(Math.Min(width, height) * 0.18)
            });
            var fill = new Border
            {
                Background = brush,
                CornerRadius = new CornerRadius(Math.Min(width, height) * 0.18),
                HorizontalAlignment = item.Direction.Equals("vertical", StringComparison.OrdinalIgnoreCase)
                    ? HorizontalAlignment.Stretch : HorizontalAlignment.Left,
                VerticalAlignment = item.Direction.Equals("vertical", StringComparison.OrdinalIgnoreCase)
                    ? VerticalAlignment.Bottom : VerticalAlignment.Stretch,
                Width = item.Direction.Equals("vertical", StringComparison.OrdinalIgnoreCase) ? width : width * fraction,
                Height = item.Direction.Equals("vertical", StringComparison.OrdinalIgnoreCase) ? height * fraction : height,
                Opacity = Math.Clamp(item.Opacity, 0, 1)
            };
            host.Children.Add(fill);
        }
        else
        {
            var points = new PointCollection();
            const int count = 24;
            var plotPadding = stroke;
            var plotWidth = Math.Max(1, width - 2 * plotPadding);
            var plotHeight = Math.Max(1, height - 2 * plotPadding);
            for (var index = 0; index < count; index++)
            {
                var x = plotPadding + plotWidth * index / (count - 1.0);
                var wave = 0.5 + 0.32 * Math.Sin(index * 0.48) + 0.12 * Math.Sin(index * 1.13);
                var y = plotPadding + plotHeight * (1.0 - Math.Clamp(wave, 0.05, 0.95));
                points.Add(new Point(x, y));
            }
            host.Children.Add(new Polyline
            {
                Points = points,
                Stroke = brush,
                StrokeThickness = stroke,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Opacity = Math.Clamp(item.Opacity, 0, 1)
            });
        }

        if (item.ShowValue && !item.Type.Equals("sparkline", StringComparison.OrdinalIgnoreCase))
        {
            host.Children.Add(new TextBlock
            {
                Text = item.Text,
                Foreground = brush,
                FontSize = Math.Clamp(Math.Round(item.FontSize), 8, 48) * PreviewDpToDip,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            });
        }
        return host;
    }

    private static PointCollection BuildArcPoints(double width, double height, double sweep, double fraction, double inset)
    {
        var points = new PointCollection();
        var radiusX = Math.Max(1, width / 2 - inset);
        var radiusY = Math.Max(1, height / 2 - inset);
        var cx = width / 2;
        var cy = height / 2;
        var start = 270 - sweep / 2;
        var end = start + sweep * Math.Clamp(fraction, 0, 1);
        var segments = Math.Max(2, (int)Math.Ceiling(sweep * Math.Clamp(fraction, 0, 1) / 5));
        for (var i = 0; i <= segments; i++)
        {
            var angle = (start + (end - start) * i / segments) * Math.PI / 180.0;
            points.Add(new Point(cx + Math.Cos(angle) * radiusX, cy + Math.Sin(angle) * radiusY));
        }
        return points;
    }

    private void Element_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Border sourceBorder || sourceBorder.Tag is not WidgetElement item) return;

        _selected = item;
        if (!ReferenceEquals(ElementsList.SelectedItem, item))
            ElementsList.SelectedItem = item;
        else
        {
            UpdateInspector();
            RefreshCanvas();
        }

        // Capture the stable Canvas rather than a Border that can be recreated
        // whenever selection changes and the preview is redrawn.
        var pointer = e.GetPosition(DesignCanvas);
        _dragOffset = new Point(
            pointer.X - item.X * PreviewWidth,
            pointer.Y - item.Y * PreviewHeight);
        _dragging = true;
        DesignCanvas.CaptureMouse();
        e.Handled = true;
    }

    private void DesignCanvas_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_dragging || e.LeftButton != MouseButtonState.Pressed || _selected == null) return;

        var point = e.GetPosition(DesignCanvas);
        _selected.X = Math.Clamp((point.X - _dragOffset.X) / Math.Max(1, PreviewWidth), 0, 0.98);
        _selected.Y = Math.Clamp((point.Y - _dragOffset.Y) / Math.Max(1, PreviewHeight), 0, 0.98);

        var activeBorder = DesignCanvas.Children.OfType<Border>()
            .FirstOrDefault(candidate => ReferenceEquals(candidate.Tag, _selected));
        if (activeBorder != null)
        {
            Canvas.SetLeft(activeBorder, _selected.X * PreviewWidth);
            Canvas.SetTop(activeBorder, _selected.Y * PreviewHeight);
        }
        UpdatePositionFields();
    }

    private void DesignCanvas_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_dragging) return;
        _dragging = false;
        DesignCanvas.ReleaseMouseCapture();
        UpdateInspector();
        StatusText.Text = "Положение элемента изменено";
        e.Handled = true;
    }

    private void UpdatePositionFields()
    {
        _updatingInspector = true;
        XBox.Text = _selected?.X.ToString("0.###", CultureInfo.InvariantCulture) ?? "";
        YBox.Text = _selected?.Y.ToString("0.###", CultureInfo.InvariantCulture) ?? "";
        if (_selected != null)
        {
            SetSliderFromText(XSlider, XBox.Text);
            SetSliderFromText(YSlider, YBox.Text);
        }
        _updatingInspector = false;
    }

    private static TextAlignment ParseAlignment(string value) =>
        value.Equals("Center", StringComparison.OrdinalIgnoreCase) ? TextAlignment.Center :
        value.Equals("Right", StringComparison.OrdinalIgnoreCase) ? TextAlignment.Right : TextAlignment.Left;

    private static Brush CreateBrush(string? value, Color fallback)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(value)) return new SolidColorBrush(fallback);
            return new BrushConverter().ConvertFromString(value) as Brush ?? new SolidColorBrush(fallback);
        }
        catch { return new SolidColorBrush(fallback); }
    }
}
