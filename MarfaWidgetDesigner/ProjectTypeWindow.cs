using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MarfaWidgetDesigner;

public sealed class ProjectTypeWindow : Window
{
    private static readonly Brush Panel = new SolidColorBrush(Color.FromRgb(32, 38, 48));
    private static readonly Brush Accent = new SolidColorBrush(Color.FromRgb(57, 120, 213));

    public ProjectTypeWindow()
    {
        Title = "Marfa Widget Designer";
        Width = 620;
        Height = 430;
        MinWidth = 560;
        MinHeight = 390;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = new SolidColorBrush(Color.FromRgb(23, 26, 32));
        Foreground = Brushes.White;

        var root = new StackPanel { Margin = new Thickness(30), VerticalAlignment = VerticalAlignment.Center };
        root.Children.Add(new TextBlock
        {
            Text = "Что будем создавать?",
            FontSize = 27,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brushes.White,
            Margin = new Thickness(0, 0, 0, 8)
        });
        root.Children.Add(new TextBlock
        {
            Text = "Выберите тип проекта. Каждый тип пока редактируется отдельно.",
            FontSize = 14,
            Foreground = new SolidColorBrush(Color.FromRgb(180, 190, 204)),
            Margin = new Thickness(0, 0, 0, 22)
        });

        root.Children.Add(CreateChoice("MQTT-виджет", "Макет с датчиками, значениями и графическими элементами.",
            () => OpenWindow(new MainWindow())));
        root.Children.Add(CreateChoice("Кнопка", "Один элемент управления с одной визуальной конфигурацией.",
            () => OpenWindow(new ControlWidgetEditorWindow(ControlWidgetKind.Button))));
        root.Children.Add(CreateChoice("Переключатель", "Два состояния: ВКЛ и ВЫКЛ, с отдельным оформлением.",
            () => OpenWindow(new ControlWidgetEditorWindow(ControlWidgetKind.Toggle))));

        Content = root;
    }

    private Border CreateChoice(string title, string description, Action action)
    {
        var button = new Button
        {
            Background = Panel,
            BorderBrush = new SolidColorBrush(Color.FromRgb(67, 78, 94)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(18, 14, 18, 14),
            Margin = new Thickness(0, 0, 0, 10),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Cursor = System.Windows.Input.Cursors.Hand
        };
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 18,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brushes.White
        });
        stack.Children.Add(new TextBlock
        {
            Text = description,
            FontSize = 12,
            Foreground = new SolidColorBrush(Color.FromRgb(184, 194, 208)),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 4, 0, 0)
        });
        button.Content = stack;
        button.Click += (_, _) => action();
        return new Border { Child = button, CornerRadius = new CornerRadius(8) };
    }

    private void OpenWindow(Window window)
    {
        Application.Current.MainWindow = window;
        window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        window.Show();
        Close();
    }
}
