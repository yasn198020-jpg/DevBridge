using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using MarfaWidgetDesigner.Models;

namespace MarfaWidgetDesigner.Services;

public static class LayoutFileService
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static async Task SaveAsync(string path, WidgetLayout layout)
    {
        var json = JsonSerializer.Serialize(layout, Options);
        var fullPath = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(fullPath)
            ?? throw new InvalidOperationException("Не удалось определить папку файла макета.");
        Directory.CreateDirectory(directory);
        var temporaryPath = Path.Combine(directory, $".{Path.GetFileName(fullPath)}.{Guid.NewGuid():N}.tmp");
        try
        {
            await File.WriteAllTextAsync(temporaryPath, json);
            File.Move(temporaryPath, fullPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
    }

    public static async Task<WidgetLayout> LoadAsync(string path)
    {
        var json = await File.ReadAllTextAsync(path);
        return JsonSerializer.Deserialize<WidgetLayout>(json, Options)
               ?? throw new InvalidDataException("Файл макета пуст или имеет неверный формат.");
    }
}
