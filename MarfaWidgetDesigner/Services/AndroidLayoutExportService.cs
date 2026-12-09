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
        new(StringComparer.OrdinalIgnoreCase) { "name", "value", "unit", "status", "updated", "label", "rectangle", "frame" };

    public static async Task ExportAsync(string path, WidgetLayout layout)
    {
        if (layout.Elements.Count is < 1 or > 50)
            throw new InvalidDataException("Для Android нужно от 1 до 50 элементов макета.");

        var dynamicTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var element in layout.Elements)
        {
            if (string.Equals(element.Type, "name", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(element.Type, "value", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(element.Type, "unit", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(element.Type, "status", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(element.Type, "updated", StringComparison.OrdinalIgnoreCase))
            {
                if (!dynamicTypes.Add(element.Type))
                    throw new InvalidDataException($"Динамический элемент «{element.Type}» можно добавить только один раз.");
            }
        }

        var elements = new JsonArray();

        foreach (var element in layout.Elements)
        {
            if (!SupportedTypes.Contains(element.Type))
                throw new InvalidDataException($"Android не поддерживает тип элемента «{element.Type}».");

            var color = ParseArgb(element.Color);
            var exported = new JsonObject
            {
                ["type"] = element.Type.ToLowerInvariant(),
                ["size"] = Math.Clamp((int)Math.Round(element.FontSize), 8, 96),
                ["color"] = color,
                ["x"] = Math.Clamp(element.X, 0, 0.98),
                ["y"] = Math.Clamp(element.Y, 0, 0.98),
                ["opacity"] = Math.Clamp(element.Opacity, 0, 1),
                ["text"] = element.Text,
                ["weight"] = element.FontWeight,
                ["alignment"] = element.Alignment
            };
            if (element.Type.Equals("rectangle", StringComparison.OrdinalIgnoreCase)
                || element.Type.Equals("frame", StringComparison.OrdinalIgnoreCase))
            {
                exported["width"] = Math.Clamp(element.Width, 0.02, 1);
                exported["height"] = Math.Clamp(element.Height, 0.02, 1);
                exported["strokeWidth"] = Math.Clamp(element.StrokeWidth, 0.5, 24);
            }
            elements.Add(exported);
        }

        var output = new JsonObject
        {
            ["FormatVersion"] = 1,
            ["Name"] = layout.Name,
            ["Width"] = layout.Width,
            ["Height"] = layout.Height,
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
