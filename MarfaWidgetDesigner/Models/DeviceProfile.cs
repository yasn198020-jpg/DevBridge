using System.IO;
using System.Text.Json;

namespace MarfaWidgetDesigner.Models;

public sealed class DeviceProfile
{
    public int SchemaVersion { get; set; }
    public string Manufacturer { get; set; } = "";
    public string Brand { get; set; } = "";
    public string Model { get; set; } = "";
    public string Device { get; set; } = "";
    public string AndroidRelease { get; set; } = "";
    public int AndroidSdk { get; set; }
    public string LauncherPackage { get; set; } = "";
    public ScreenMetrics Screen { get; set; } = new();
    public WidgetSizing WidgetSizing { get; set; } = new();
    public WidgetCornerRadius WidgetCornerRadius { get; set; } = new();

    public int MinWidgetWidthDp => WidgetSizing.MinWidthDp;
    public int MinWidgetHeightDp => WidgetSizing.MinHeightDp;
    public int MaxWidgetWidthDp => WidgetSizing.MaxWidthDp;
    public int MaxWidgetHeightDp => WidgetSizing.MaxHeightDp;
    public double? WidgetCornerRadiusDp => WidgetCornerRadius.Detected ? WidgetCornerRadius.RadiusDp : null;
    public string DisplayName => string.Join(" ", new[] { Manufacturer, Model }.Where(value => !string.IsNullOrWhiteSpace(value)));

    public static DeviceProfile Load(string path)
    {
        var json = File.ReadAllText(path);
        var profile = JsonSerializer.Deserialize<DeviceProfile>(json, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        }) ?? throw new InvalidDataException("Файл профиля пуст или имеет неверный формат.");
        if (profile.SchemaVersion != 1)
            throw new InvalidDataException($"Неподдерживаемая версия профиля: {profile.SchemaVersion}.");
        if (profile.Screen.WidthPx <= 0 || profile.Screen.HeightPx <= 0)
            throw new InvalidDataException("В профиле отсутствуют корректные размеры экрана.");
        return profile;
    }
}

public sealed class ScreenMetrics
{
    public int WidthPx { get; set; }
    public int HeightPx { get; set; }
    public double Density { get; set; }
    public int DensityDpi { get; set; }
    public double ScaledDensity { get; set; }
    public int WidthDp { get; set; }
    public int HeightDp { get; set; }
}

public sealed class WidgetSizing
{
    public int MinWidthDp { get; set; }
    public int MinHeightDp { get; set; }
    public int MaxWidthDp { get; set; }
    public int MaxHeightDp { get; set; }
    public int RecommendedWidthDp { get; set; }
    public int RecommendedHeightDp { get; set; }
    public bool HasPlacedWidgetInstances { get; set; }
}

public sealed class WidgetCornerRadius
{
    public double? RadiusPx { get; set; }
    public double RadiusDp { get; set; }
    public string Source { get; set; } = "unavailable";
    public bool Detected { get; set; }
}
