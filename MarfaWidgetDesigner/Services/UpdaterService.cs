using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;

namespace MarfaWidgetDesigner.Services;

internal static class UpdaterService
{
    private const string ManifestUrl =
        "https://github.com/yasn198020-jpg/DevBridge/releases/latest/download/version.json";

    private const string ArchiveUrl =
        "https://github.com/yasn198020-jpg/DevBridge/releases/latest/download/MarfaWidgetDesigner-win-x64.zip";

    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromMinutes(10)
    };

    public static async Task CheckAndOfferUpdateAsync()
    {
        try
        {
            using var response = await Http.GetAsync(ManifestUrl, HttpCompletionOption.ResponseHeadersRead);
            response.EnsureSuccessStatusCode();

            await using var manifestStream = await response.Content.ReadAsStreamAsync();
            using var manifest = await JsonDocument.ParseAsync(manifestStream);

            var root = manifest.RootElement;
            var remoteVersionText = root.GetProperty("version").GetString();
            var expectedHash = root.GetProperty("sha256").GetString();

            if (!Version.TryParse(remoteVersionText, out var remoteVersion) ||
                string.IsNullOrWhiteSpace(expectedHash))
                return;

            var localVersion = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(1, 0, 0, 0);
            if (remoteVersion <= localVersion)
                return;

            var answer = MessageBox.Show(
                $"Доступно обновление Marfa Widget Designer.\n\n" +
                $"Установлена версия: {localVersion}\nНовая версия: {remoteVersion}\n\n" +
                "Скачать и установить обновление сейчас?",
                "Обновление редактора",
                MessageBoxButton.YesNo,
                MessageBoxImage.Information);

            if (answer != MessageBoxResult.Yes)
                return;

            await DownloadAndInstallAsync(expectedHash);
        }
        catch (Exception ex)
        {
            // Отсутствие интернета или ещё не опубликованный релиз не мешают запуску редактора.
            Debug.WriteLine($"Marfa Widget Designer update check: {ex}");
        }
    }

    private static async Task DownloadAndInstallAsync(string expectedHash)
    {
        var baseDirectory = AppContext.BaseDirectory;
        var executable = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(executable))
            throw new InvalidOperationException("Не удалось определить путь к программе.");

        var tempDirectory = Path.Combine(Path.GetTempPath(), "MarfaWidgetDesignerUpdate");
        Directory.CreateDirectory(tempDirectory);

        var archivePath = Path.Combine(tempDirectory, "MarfaWidgetDesigner-win-x64.zip");
        var scriptPath = Path.Combine(tempDirectory, "install-update.ps1");

        using (var response = await Http.GetAsync(ArchiveUrl, HttpCompletionOption.ResponseHeadersRead))
        {
            response.EnsureSuccessStatusCode();
            await using var input = await response.Content.ReadAsStreamAsync();
            await using var output = new FileStream(archivePath, FileMode.Create, FileAccess.Write, FileShare.None);
            await input.CopyToAsync(output);
        }

        await using (var archive = File.OpenRead(archivePath))
        {
            var actualHash = Convert.ToHexString(await SHA256.HashDataAsync(archive)).ToLowerInvariant();
            if (!CryptographicOperations.FixedTimeEquals(
                    System.Text.Encoding.ASCII.GetBytes(actualHash),
                    System.Text.Encoding.ASCII.GetBytes(expectedHash.ToLowerInvariant())))
            {
                File.Delete(archivePath);
                throw new InvalidDataException("Контрольная сумма обновления не совпадает. Установка отменена.");
            }
        }

        static string Ps(string value) => "'" + value.Replace("'", "''") + "'";

        var script = $"""
            $ErrorActionPreference = 'Stop'
            $targetPid = {Environment.ProcessId}
            $archive = {Ps(archivePath)}
            $destination = {Ps(baseDirectory)}
            $exe = {Ps(executable)}
            $temp = {Ps(tempDirectory)}

            Wait-Process -Id $targetPid
            Expand-Archive -LiteralPath $archive -DestinationPath $destination -Force
            Start-Process -FilePath $exe -WorkingDirectory $destination
            Start-Sleep -Seconds 2
            Remove-Item -LiteralPath $archive -Force -ErrorAction SilentlyContinue
            Remove-Item -LiteralPath $PSCommandPath -Force -ErrorAction SilentlyContinue
            """;

        await File.WriteAllTextAsync(scriptPath, script);

        var updaterProcess = Process.Start(new ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = $"-NoProfile -ExecutionPolicy Bypass -File \"{scriptPath}\"",
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = tempDirectory
        });
        if (updaterProcess is null)
            throw new InvalidOperationException("Не удалось запустить установщик обновления.");

        Application.Current.Shutdown();
    }
}
