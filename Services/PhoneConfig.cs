using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace phonetolinux.Services;

public static class PhoneConfig
{
    private static readonly string ConfigDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".phonetolinux");
    private static readonly string ConfigFilePath = Path.Combine(ConfigDir, "config.json");
    private static readonly string SecretFilePath = Path.Combine(ConfigDir, "paired_device.dat");

    public const int Port = 5000;

    public class ConfigModel
    {
        [JsonPropertyName("phoneIp")]
        public string PhoneIp { get; set; } = "";

        [JsonPropertyName("autoRouteBluetoothAudio")]
        public bool? AutoRouteBluetoothAudio { get; set; }
    }

    // Static properties initialized upon application load
    public static string PhoneIp { get; set; }
    public static bool AutoRouteBluetoothAudio { get; set; } = true;
    public static string PairingSecret { get; set; } = LoadSavedSecret();

    static PhoneConfig()
    {
        var model = LoadConfigModel();
        PhoneIp = model.PhoneIp ?? string.Empty;
        AutoRouteBluetoothAudio = model.AutoRouteBluetoothAudio ?? true;
    }

    private static ConfigModel LoadConfigModel()
    {
        try
        {
            if (File.Exists(ConfigFilePath))
            {
                string json = File.ReadAllText(ConfigFilePath);
                var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
                var config = JsonSerializer.Deserialize<ConfigModel>(json, options);
                if (config != null)
                {
                    return config;
                }
            }
        }
        catch (Exception) { }

        return new ConfigModel();
    }

    private static void SaveConfigModel()
    {
        try
        {
            Directory.CreateDirectory(ConfigDir);
            var config = new ConfigModel
            {
                PhoneIp = PhoneIp,
                AutoRouteBluetoothAudio = AutoRouteBluetoothAudio
            };
            var options = new JsonSerializerOptions { WriteIndented = true };
            string json = JsonSerializer.Serialize(config, options);
            File.WriteAllText(ConfigFilePath, json);
        }
        catch (Exception) { }
    }

    private static string LoadSavedSecret()
    {
        try
        {
            if (File.Exists(SecretFilePath))
            {
                return File.ReadAllText(SecretFilePath).Trim();
            }
        }
        catch (Exception) { }

        return string.Empty;
    }

    public static void SaveIp(string newIp)
    {
        PhoneIp = newIp;
        SaveConfigModel();
    }

    public static void SaveAutoRouteBluetoothAudio(bool enabled)
    {
        AutoRouteBluetoothAudio = enabled;
        SaveConfigModel();
    }

    public static void SaveSecret(string newSecret)
    {
        try
        {
            PairingSecret = newSecret;
            Directory.CreateDirectory(ConfigDir);
            File.WriteAllText(SecretFilePath, newSecret.Trim());
        }
        catch (Exception) { }
    }

    public static string GetStorageDirectory()
    {
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(localAppData))
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (string.IsNullOrWhiteSpace(home))
                home = Environment.GetEnvironmentVariable("HOME") ?? "/tmp";
            localAppData = Path.Combine(home, ".local", "share");
        }

        string dir = Path.Combine(localAppData, "phonetolinux");
        Directory.CreateDirectory(dir);
        return dir;
    }

    public static string GetBaseUrl() => $"http://{PhoneIp}:{Port}";
}
