using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace MarfaWidgetDesigner;

public enum ControlWidgetKind
{
    Button,
    Toggle
}

public sealed class ControlWidgetEditorWindow : Window
{
    private readonly ControlWidgetKind _kind;
    private readonly TextBox _width = Field("160");
    private readonly TextBox _height = Field("72");
    private readonly TextBox _onLabel = Field("ВКЛ");
    private readonly TextBox _offLabel = Field("Кнопка");
    private readonly TextBox _onColor = Field("#FF2E7D32");
    private readonly TextBox _offColor = Field("#FF245B91");
    private readonly TextBox _onTextColor = Field("#FFFFFFFF");
    private readonly TextBox _offTextColor = Field("#FFFFFFFF");
    private readonly TextBox _textSize = Field("19");
    private readonly TextBox _onImage = Field("");
    private readonly TextBox _offImage = Field("");
    private readonly TextBox _imageWidth = Field("120");
    private readonly TextBox _imageHeight = Field("72");
    private readonly TextBox _imageX = Field("20");
    private readonly TextBox _imageY = Field("0");
    private readonly TextBlock _previewLabel = new();
    private readonly Border _preview = new();
    private readonly System.Windows.Controls.Image _previewImage = new() { Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private bool _previewOn;

    public ControlWidgetEditorWindow(ControlWidgetKind kind)
    {
        _kind = kind;
        var isToggle = kind == ControlWidgetKind.Toggle;
        Title = isToggle ? "Редактор переключателя — Marfa" : "Редактор кнопки — Marfa";
        Width = 1040;
        Height = 760;
        MinWidth = 850;
        MinHeight = 620;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Brush("#171A20");
        Foreground = Brushes.White;

        var root = new Grid { Margin = new Thickness(22) };
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.15, GridUnitType.Star) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.85, GridUnitType.Star) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var form = new StackPanel { Margin = new Thickness(0, 0, 24, 0) };
        form.Children.Add(new TextBlock
        {
            Text = isToggle ? "Настройка переключателя" : "Настройка кнопки",
            FontSize = 24, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White,
            Margin = new Thickness(0, 0, 0, 5)
        });
        form.Children.Add(new TextBlock
        {
            Text = "Настройте внешний вид и размеры. MQTT-привязка будет добавлена позже.",
            Foreground = Brush("#B8C0CC"), TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 14)
        });

        AddSection(form, "Размер виджета (dp)");
        var dimensions = new Grid();
        dimensions.ColumnDefinitions.Add(new ColumnDefinition());
        dimensions.ColumnDefinitions.Add(new ColumnDefinition());
        var widthPanel = new StackPanel { Margin = new Thickness(0, 0, 8, 0) };
        widthPanel.Children.Add(Label("Ширина"));
        widthPanel.Children.Add(_width);
        var heightPanel = new StackPanel();
        heightPanel.Children.Add(Label("Высота"));
        heightPanel.Children.Add(_height);
        dimensions.Children.Add(widthPanel);
        Grid.SetColumn(heightPanel, 1);
        dimensions.Children.Add(heightPanel);
        form.Children.Add(dimensions);

        AddSection(form, isToggle ? "Надписи и оформление состояний" : "Надпись и оформление");
        if (isToggle)
            AddField(form, "Надпись при ВКЛ", _onLabel);
        else
            _onLabel.Text = "";
        AddField(form, isToggle ? "Надпись при ВЫКЛ" : "Надпись кнопки", _offLabel);

        var colors = new Grid();
        colors.ColumnDefinitions.Add(new ColumnDefinition());
        colors.ColumnDefinitions.Add(new ColumnDefinition());
        AddColorColumn(colors, 0, "Фон ВКЛ", _onColor, "Текст ВКЛ", _onTextColor);
        AddColorColumn(colors, 1, "Фон ВЫКЛ / кнопки", _offColor, "Текст ВЫКЛ / кнопки", _offTextColor);
        form.Children.Add(colors);
        AddField(form, "Размер текста (10–48 sp)", _textSize);

        AddSection(form, "Изображения состояний (необязательно)");
        AddImagePicker(form, "Изображение ВКЛ", _onImage);
        AddImagePicker(form, isToggle ? "Изображение ВЫКЛ" : "Изображение кнопки", _offImage);
        AddSection(form, "Размер и положение изображения (dp)");
        var imageLayout = new Grid();
        for (var i = 0; i < 4; i++) imageLayout.ColumnDefinitions.Add(new ColumnDefinition());
        AddImageLayoutField(imageLayout, 0, "Ширина", _imageWidth);
        AddImageLayoutField(imageLayout, 1, "Высота", _imageHeight);
        AddImageLayoutField(imageLayout, 2, "Позиция X", _imageX);
        AddImageLayoutField(imageLayout, 3, "Позиция Y", _imageY);
        form.Children.Add(imageLayout);

        var save = new Button
        {
            Content = "Сохранить проект JSON",
            Background = Brush("#3978D5"),
            Foreground = Brushes.White,
            Padding = new Thickness(18, 10, 18, 10),
            Margin = new Thickness(0, 18, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left
        };
        save.Click += Save_Click;
        form.Children.Add(save);

        var scroll = new ScrollViewer { Content = form, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        root.Children.Add(scroll);

        var previewPanel = new StackPanel { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        previewPanel.Children.Add(new TextBlock
        {
            Text = "Предпросмотр",
            FontSize = 18, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White,
            Margin = new Thickness(0, 0, 0, 16)
        });
        _preview.Width = 260;
        _preview.Height = 116;
        _preview.CornerRadius = new CornerRadius(14);
        _preview.BorderBrush = Brush("#667080");
        _preview.BorderThickness = new Thickness(1);
        _preview.HorizontalAlignment = HorizontalAlignment.Center;
        _preview.VerticalAlignment = VerticalAlignment.Center;
        var previewContent = new Grid();
        var imageCanvas = new Canvas { ClipToBounds = true };
        imageCanvas.Children.Add(_previewImage);
        previewContent.Children.Add(imageCanvas);
        _previewLabel.VerticalAlignment = VerticalAlignment.Bottom;
        _previewLabel.HorizontalAlignment = HorizontalAlignment.Stretch;
        _previewLabel.Background = new SolidColorBrush(Color.FromArgb(150, 0, 0, 0));
        _previewLabel.Padding = new Thickness(6, 4, 6, 4);
        previewContent.Children.Add(_previewLabel);
        _preview.Child = previewContent;
        _previewLabel.Text = isToggle ? "ВЫКЛ" : "КНОПКА";
        _previewLabel.FontSize = 19;
        _previewLabel.FontWeight = FontWeights.SemiBold;
        _previewLabel.HorizontalAlignment = HorizontalAlignment.Center;
        _previewLabel.VerticalAlignment = VerticalAlignment.Center;
        _previewLabel.TextAlignment = TextAlignment.Center;
        previewPanel.Children.Add(_preview);
        if (isToggle)
        {
            var switchPreview = new Button
            {
                Content = "Переключить состояние",
                Margin = new Thickness(0, 18, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Center
            };
            switchPreview.Click += (_, _) => { _previewOn = !_previewOn; UpdatePreview(); };
            previewPanel.Children.Add(switchPreview);
        }
        var previewHint = new TextBlock
        {
            Text = "Предпросмотр условный. Точное отображение зависит от размеров и оформления Android-виджета.",
            Foreground = Brush("#9AA5B4"), TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(8, 16, 8, 0), MaxWidth = 300
        };
        previewPanel.Children.Add(previewHint);
        Grid.SetColumn(previewPanel, 1);
        root.Children.Add(previewPanel);

        Content = root;
        foreach (var box in new[] { _onLabel, _offLabel, _onColor, _offColor, _onTextColor, _offTextColor, _textSize, _onImage, _offImage, _imageWidth, _imageHeight, _imageX, _imageY })
            box.TextChanged += (_, _) => UpdatePreview();
        UpdatePreview();
    }

    private void AddColorColumn(Grid grid, int column, string backgroundTitle, TextBox background, string textTitle, TextBox text)
    {
        var panel = new StackPanel { Margin = new Thickness(column == 0 ? 0 : 8, 0, 8, 0) };
        panel.Children.Add(Label(backgroundTitle));
        panel.Children.Add(background);
        panel.Children.Add(Label(textTitle));
        panel.Children.Add(text);
        Grid.SetColumn(panel, column);
        grid.Children.Add(panel);
    }

    private void AddImagePicker(Panel parent, string title, TextBox target)
    {
        var row = new Grid { Margin = new Thickness(0, 2, 0, 8) };
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        target.Margin = new Thickness(0, 3, 8, 3);
        row.Children.Add(target);
        var browse = new Button { Content = "Обзор…", Padding = new Thickness(10, 5, 10, 5) };
        browse.Click += (_, _) =>
        {
            var dialog = new OpenFileDialog
            {
                Title = title,
                Filter = "Изображения|*.png;*.jpg;*.jpeg;*.webp;*.bmp|Все файлы|*.*"
            };
            if (dialog.ShowDialog(this) == true) target.Text = dialog.FileName;
        };
        Grid.SetColumn(browse, 1);
        row.Children.Add(browse);
        parent.Children.Add(Label(title));
        parent.Children.Add(row);
    }

    private void AddImageLayoutField(Grid grid, int column, string title, TextBox input)
    {
        var panel = new StackPanel { Margin = new Thickness(column == 0 ? 0 : 6, 0, 6, 0) };
        panel.Children.Add(Label(title));
        input.Margin = new Thickness(0, 3, 0, 8);
        panel.Children.Add(input);
        Grid.SetColumn(panel, column);
        grid.Children.Add(panel);
    }

    private void AddField(Panel parent, string title, TextBox input)
    {
        parent.Children.Add(Label(title));
        input.Margin = new Thickness(0, 3, 0, 8);
        parent.Children.Add(input);
    }

    private static void AddSection(Panel parent, string title)
    {
        parent.Children.Add(new TextBlock
        {
            Text = title, FontSize = 15, FontWeight = FontWeights.SemiBold,
            Foreground = Brush("#78A9F5"), Margin = new Thickness(0, 13, 0, 3)
        });
    }

    private static TextBlock Label(string value) => new()
    {
        Text = value, Foreground = Brush("#B8C0CC"), Margin = new Thickness(0, 3, 0, 0)
    };

    private static TextBox Field(string value) => new()
    {
        Text = value, Padding = new Thickness(7, 5, 7, 5),
        Background = Brush("#15191F"), Foreground = Brushes.White,
        BorderBrush = Brush("#46505E"), CaretBrush = Brushes.White
    };

    private static SolidColorBrush Brush(string color) =>
        new((Color)ColorConverter.ConvertFromString(color)!);

    private void UpdatePreview()
    {
        var isToggle = _kind == ControlWidgetKind.Toggle;
        var active = isToggle && _previewOn;
        _previewLabel.Text = active
            ? _onLabel.Text
            : _offLabel.Text;
        _preview.Background = BrushOrDefault(active ? _onColor.Text : _offColor.Text,
            active ? "#FF2E7D32" : "#FF245B91");
        _previewLabel.Foreground = BrushOrDefault(active ? _onTextColor.Text : _offTextColor.Text, "#FFFFFFFF");
        _previewImage.Source = LoadPreviewImage(active ? _onImage.Text : _offImage.Text);
        var widgetWidth = ReadPositive(_width.Text, 160);
        var widgetHeight = ReadPositive(_height.Text, 72);
        var imageWidth = ReadPositive(_imageWidth.Text, 120);
        var imageHeight = ReadPositive(_imageHeight.Text, 72);
        var scaleX = _preview.Width / widgetWidth;
        var scaleY = _preview.Height / widgetHeight;
        _previewImage.Width = Math.Max(1, imageWidth * scaleX);
        _previewImage.Height = Math.Max(1, imageHeight * scaleY);
        Canvas.SetLeft(_previewImage, ReadNonNegative(_imageX.Text) * scaleX);
        Canvas.SetTop(_previewImage, ReadNonNegative(_imageY.Text) * scaleY);
        if (int.TryParse(_textSize.Text, out var size))
            _previewLabel.FontSize = Math.Clamp(size, 10, 48);
    }

    private static int ReadPositive(string value, int fallback) =>
        int.TryParse(value, out var parsed) && parsed > 0 ? parsed : fallback;

    private static int ReadNonNegative(string value) =>
        int.TryParse(value, out var parsed) && parsed >= 0 ? parsed : 0;

    private static BitmapImage? LoadPreviewImage(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.UriSource = new Uri(Path.GetFullPath(path), UriKind.Absolute);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch
        {
            return null;
        }
    }

    private static SolidColorBrush BrushOrDefault(string value, string fallback)
    {
        try { return Brush(value); }
        catch { return Brush(fallback); }
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(_width.Text, out var width) || width < 1 ||
            !int.TryParse(_height.Text, out var height) || height < 1 ||
            !int.TryParse(_imageWidth.Text, out var imageWidth) || imageWidth < 1 ||
            !int.TryParse(_imageHeight.Text, out var imageHeight) || imageHeight < 1 ||
            !int.TryParse(_imageX.Text, out var imageX) || imageX < 0 ||
            !int.TryParse(_imageY.Text, out var imageY) || imageY < 0)
        {
            MessageBox.Show(this, "Ширина и высота должны быть положительными числами в dp.", "Проверьте размер",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var dialog = new SaveFileDialog
        {
            Title = "Сохранить проект кнопки Marfa",
            Filter = "Проект управления Marfa (*.json)|*.json",
            DefaultExt = ".json",
            AddExtension = true,
            FileName = _kind == ControlWidgetKind.Toggle ? "marfa-toggle.json" : "marfa-button.json"
        };
        if (dialog.ShowDialog(this) != true) return;

        try
        {
            Brush(_onColor.Text);
            Brush(_offColor.Text);
            Brush(_onTextColor.Text);
            Brush(_offTextColor.Text);
            var size = int.TryParse(_textSize.Text, out var parsed) ? Math.Clamp(parsed, 10, 48) : 19;
            var model = new ControlWidgetProject
        {
            Schema = "marfa-control-widget",
            SchemaVersion = 1,
            Type = _kind == ControlWidgetKind.Toggle ? "TOGGLE" : "BUTTON",
            WidthDp = width,
            HeightDp = height,
            OnLabel = _kind == ControlWidgetKind.Toggle ? _onLabel.Text : "",
            OffLabel = _offLabel.Text,
            OnColor = _onColor.Text.Trim(),
            OffColor = _offColor.Text.Trim(),
            OnTextColor = _onTextColor.Text.Trim(),
            OffTextColor = _offTextColor.Text.Trim(),
            TextSize = size,
            ImageWidthDp = imageWidth,
            ImageHeightDp = imageHeight,
            ImageXDp = imageX,
            ImageYDp = imageY,
            OnImageData = ReadImageDataUri(_onImage.Text),
            OffImageData = ReadImageDataUri(_offImage.Text)
        };
            var json = JsonSerializer.Serialize(model, new JsonSerializerOptions
            {
                WriteIndented = true,
                DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
            });
            File.WriteAllText(dialog.FileName, json);
            MessageBox.Show(this, $"Проект сохранён:\n{dialog.FileName}", "Marfa Widget Designer",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Не удалось сохранить проект:\n{ex.Message}", "Ошибка",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private static string? ReadImageDataUri(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        var extension = Path.GetExtension(path).ToLowerInvariant();
        var mime = extension switch
        {
            ".jpg" or ".jpeg" => "image/jpeg",
            ".webp" => "image/webp",
            ".bmp" => "image/bmp",
            _ => "image/png"
        };
        return $"data:{mime};base64,{Convert.ToBase64String(File.ReadAllBytes(path))}";
    }

    private sealed class ControlWidgetProject
    {
        public string Schema { get; set; } = "";
        public int SchemaVersion { get; set; }
        public string Type { get; set; } = "";
        public int WidthDp { get; set; }
        public int HeightDp { get; set; }
        public string OnLabel { get; set; } = "";
        public string OffLabel { get; set; } = "";
        public string OnColor { get; set; } = "";
        public string OffColor { get; set; } = "";
        public string OnTextColor { get; set; } = "";
        public string OffTextColor { get; set; } = "";
        public int TextSize { get; set; }
        public int ImageWidthDp { get; set; }
        public int ImageHeightDp { get; set; }
        public int ImageXDp { get; set; }
        public int ImageYDp { get; set; }
        public string? OnImageData { get; set; }
        public string? OffImageData { get; set; }
    }
}
