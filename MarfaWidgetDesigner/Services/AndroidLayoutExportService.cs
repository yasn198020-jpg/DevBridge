using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows.Media;
using MarfaWidgetDesigner.Models;

namespace MarfaWidgetDesigner.Services;

public static class AndroidLayoutExportService
{
    private static readonly HashSet<string> SupportedTypes =
        new(StringComparer.OrdinalIgnoreCase) { "name", "value", "unit", "status", "updated", "label", "rectangle", "frame", "arcGauge", "linearBar", "sparkline", "image" };

    public static async Task ExportAsync(string path, WidgetLayout layout)
    {
        if (layout.Elements.Count is < 1 or > 50)
            throw new InvalidDataException("Для Android нужно от 1 до 50 элементов макета.");

        var elementIds = new HashSet<string>(StringComparer.Ordinal);
        long totalImageBytes = 0;
        foreach (var element in layout.Elements)
        {
            if (string.IsNullOrWhiteSpace(element.Id) || !elementIds.Add(element.Id))
                throw new InvalidDataException("Каждый элемент должен иметь уникальный ID.");
            if (element.Type.Equals("image", StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrWhiteSpace(element.ImageData))
                    throw new InvalidDataException("Для элемента «Изображение» не выбрана картинка.");
                if (element.ImageData.Length > 1_400_000)
                    throw new InvalidDataException("Данные одного изображения превышают допустимый размер.");
                byte[] imageBytes;
                try { imageBytes = Convert.FromBase64String(element.ImageData); }
                catch (FormatException ex) { throw new InvalidDataException("Данные изображения повреждены.", ex); }
                if (imageBytes.Length > 1_048_576)
                    throw new InvalidDataException("Размер одной картинки после обработки не должен превышать 1 МБ.");
                totalImageBytes += imageBytes.Length;
                if (totalImageBytes > 3_145_728)
                    throw new InvalidDataException("Общий размер изображений в макете не должен превышать 3 МБ.");
            }
            if ((element.Type.Equals("arcGauge", StringComparison.OrdinalIgnoreCase) ||
                 element.Type.Equals("linearBar", StringComparison.OrdinalIgnoreCase)) &&
                (!double.IsFinite(element.MinValue) || !double.IsFinite(element.MaxValue) ||
                 element.MaxValue <= element.MinValue))
                throw new InvalidDataException($"Для элемента «{element.Type}» максимум должен быть больше минимума.");
            if (element.UseOwnColors &&
                (!double.IsFinite(element.ElementThreshold1) ||
                 !double.IsFinite(element.ElementThreshold2) ||
                 element.ElementThreshold1 >= element.ElementThreshold2))
                throw new InvalidDataException($"Цветовые пороги элемента «{element.Text}» должны идти по возрастанию.");
        }

        var elements = new JsonArray();

        foreach (var element in layout.Elements)
        {
            if (!SupportedTypes.Contains(element.Type))
                throw new InvalidDataException($"Android не поддерживает тип элемента «{element.Type}».");

            var color = ParseArgb(element.Color);
            var type = element.Type.ToLowerInvariant() switch
            {
                "arcgauge" => "arcGauge",
                "linearbar" => "linearBar",
                _ => element.Type.ToLowerInvariant()
            };
            var exported = new JsonObject
            {
                ["id"] = element.Id,
                ["type"] = type,
                ["size"] = Math.Clamp((int)Math.Round(element.FontSize), 8, 96),
                ["color"] = color,
                ["x"] = Math.Clamp(element.X, 0, 0.98),
                ["y"] = Math.Clamp(element.Y, 0, 0.98),
                ["width"] = Math.Clamp(element.Width, 0.02, 1),
                ["height"] = Math.Clamp(element.Height, 0.02, 1),
                ["strokeWidth"] = Math.Clamp(element.StrokeWidth, 0.5, 24),
                ["opacity"] = Math.Clamp(element.Opacity, 0, 1),
                ["filled"] = element.Filled,
                ["visible"] = element.IsVisible,
                ["text"] = element.Text,
                ["weight"] = element.FontWeight,
                ["alignment"] = element.Alignment,
                ["minValue"] = element.MinValue,
                ["maxValue"] = element.MaxValue,
                ["sweepAngle"] = Math.Clamp(element.SweepAngle, 90, 360),
                ["historyPeriodMs"] = Math.Clamp(element.HistoryPeriodMs, 60000L, 2592000000L),
                ["direction"] = element.Direction.Equals("vertical", StringComparison.OrdinalIgnoreCase)
                    ? "vertical" : "horizontal",
                ["showValue"] = element.ShowValue,
                ["useOwnColors"] = element.UseOwnColors,
                ["belowColor"] = ParseArgb(element.BelowColor),
                ["colorThresholds"] = new JsonArray
                {
                    new JsonObject
                    {
                        ["value"] = element.ElementThreshold1,
                        ["color"] = ParseArgb(element.ElementThreshold1Color)
                    },
                    new JsonObject
                    {
                        ["value"] = element.ElementThreshold2,
                        ["color"] = ParseArgb(element.ElementThreshold2Color)
                    }
                }
            };
            if (type == "image")
            {
                exported["imageData"] = element.ImageData;
                exported["imageFit"] = element.ImageFit is "cover" or "stretch" ? element.ImageFit : "contain";
            }
            elements.Add(exported);
        }

        var output = new JsonObject
        {
            ["FormatVersion"] = 2,
            ["Name"] = layout.Name,
            // The Android importer stores design dimensions as integer dp.
            // Export the same rounded dimensions shown by the Windows preview.
            ["Width"] = (int)Math.Round(layout.Width, MidpointRounding.AwayFromZero),
            ["Height"] = (int)Math.Round(layout.Height, MidpointRounding.AwayFromZero),
            ["BackgroundColor"] = layout.BackgroundColor,
            ["BelowColor"] = ParseArgb(layout.BelowValueColor),
            ["Thresholds"] = new JsonArray
            {
                new JsonObject
                {
                    ["value"] = layout.Threshold1,
                    ["color"] = ParseArgb(layout.Threshold1Color)
                },
                new JsonObject
                {
                    ["value"] = layout.Threshold2,
                    ["color"] = ParseArgb(layout.Threshold2Color)
                }
            },
            ["Elements"] = elements
        };

        if (layout.Threshold1 >= layout.Threshold2)
            throw new InvalidDataException("Порог 1 должен быть меньше порога 2.");

        var json = output.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(path, json);
    }

    private static int ParseArgb(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new InvalidDataException("У элемента не задан цвет.");

        try
        {
            var color = (Color)ColorConverter.ConvertFromString(value)!;
            var argb = ((uint)color.A << 24) | ((uint)color.R << 16) |
                       ((uint)color.G << 8) | color.B;
            return unchecked((int)argb);
        }
        catch (Exception ex)
        {
            throw new InvalidDataException(
                $"Неверный цвет «{value}». Используйте HEX вида #AARRGGBB или #RRGGBB.", ex);
        }
    }
}
