using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace phonetolinux.Services;

public class UpdateInfo
{
    [JsonPropertyName("version")]
    public string Version { get; set; } = "";

    [JsonPropertyName("downloadUrl")]
    public string DownloadUrl { get; set; } = "";

    [JsonPropertyName("changelog")]
    public string Changelog { get; set; } = "";
}

public static class UpdateService
{
    private const string VersionJsonUrl = "https://raw.githubusercontent.com/ihusky02/phonetolinuxdesktop/refs/heads/main/version.json";

    public static async Task<(bool hasUpdate, string? newVersion, string? changelog, string? downloadUrl)> CheckForUpdatesAsync()
    {
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            client.DefaultRequestHeaders.Add("User-Agent", "phonetolinux-updater");

            string json = await client.GetStringAsync(VersionJsonUrl);
            json = json.Trim();

            if (!json.StartsWith("{"))
            {
                int firstBrace = json.IndexOf('{');
                if (firstBrace != -1)
                {
                    json = json.Substring(firstBrace);
                }
            }

            var updateInfo = JsonSerializer.Deserialize<UpdateInfo>(json);
            if (updateInfo == null || string.IsNullOrEmpty(updateInfo.Version))
            {
                return (false, null, null, null);
            }

            Version currentVersion = typeof(UpdateService).Assembly.GetName().Version ?? new Version(1, 0, 0, 0);
            Version latestVersion = new Version(updateInfo.Version);

            if (latestVersion > currentVersion)
            {
                return (true, updateInfo.Version, updateInfo.Changelog, updateInfo.DownloadUrl);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[UPDATE SERVICE ERROR] Exception caught during update check: {ex.Message}");
        }

        return (false, null, null, null);
    }

    public static async Task DownloadAndInstallUpdateAsync(string downloadUrl)
    {
        try
        {
            if (downloadUrl.EndsWith(".snap", StringComparison.OrdinalIgnoreCase))
            {
                using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
                client.DefaultRequestHeaders.Add("User-Agent", "phonetolinux-updater");

                byte[] fileBytes = await client.GetByteArrayAsync(downloadUrl);
                string tempFilePath = Path.Combine(Path.GetTempPath(), "phonetolinuxdesktop_update.snap");
                await File.WriteAllBytesAsync(tempFilePath, fileBytes);

                Process.Start(new ProcessStartInfo
                {
                    FileName = "pkexec",
                    Arguments = $"snap install --dangerous \"{tempFilePath}\"",
                    UseShellExecute = false
                });
                return;
            }

            // Open release download page in default browser
            Process.Start(new ProcessStartInfo
            {
                FileName = "xdg-open",
                Arguments = downloadUrl,
                UseShellExecute = false
            });
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[UPDATE ERROR] Error during update installation: {ex.Message}");
        }
    }
}
