using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace phonetolinux.Services;

/// <summary>
/// Manages persistent local application configuration including phone IP, pairing secret, and device display preferences.
/// </summary>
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

        [JsonPropertyName("deviceFamilyOverride")]
        public string DeviceFamilyOverride { get; set; } = "auto";

        [JsonPropertyName("customDeviceName")]
        public string CustomDeviceName { get; set; } = "";

        [JsonPropertyName("lastDeviceName")]
        public string LastDeviceName { get; set; } = "";

        [JsonPropertyName("lastManufacturer")]
        public string LastManufacturer { get; set; } = "";

        [JsonPropertyName("lastModel")]
        public string LastModel { get; set; } = "";
    }

    private static ConfigModel _currentConfig = LoadConfigModel();

    // Static properties initialized upon application load
    public static string PhoneIp
    {
        get => _currentConfig.PhoneIp;
        set => _currentConfig.PhoneIp = value ?? string.Empty;
    }

    public static string DeviceFamilyOverride
    {
        get => string.IsNullOrWhiteSpace(_currentConfig.DeviceFamilyOverride) ? "auto" : _currentConfig.DeviceFamilyOverride;
        set => _currentConfig.DeviceFamilyOverride = string.IsNullOrWhiteSpace(value) ? "auto" : value;
    }

    public static string CustomDeviceName
    {
        get => _currentConfig.CustomDeviceName;
        set => _currentConfig.CustomDeviceName = value ?? string.Empty;
    }

    public static string LastDeviceName
    {
        get => _currentConfig.LastDeviceName;
        set => _currentConfig.LastDeviceName = value ?? string.Empty;
    }

    public static string LastManufacturer
    {
        get => _currentConfig.LastManufacturer;
        set => _currentConfig.LastManufacturer = value ?? string.Empty;
    }

    public static string LastModel
    {
        get => _currentConfig.LastModel;
        set => _currentConfig.LastModel = value ?? string.Empty;
    }

    public static string PairingSecret { get; set; } = LoadSavedSecret();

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

    /// <summary>
    /// Persists the entire configuration model to ~/.phonetolinux/config.json.
    /// </summary>
    public static void SaveConfig()
    {
        try
        {
            Directory.CreateDirectory(ConfigDir);
            var options = new JsonSerializerOptions { WriteIndented = true };
            string json = JsonSerializer.Serialize(_currentConfig, options);
            File.WriteAllText(ConfigFilePath, json);
        }
        catch (Exception) { }
    }

    public static void SaveIp(string newIp)
    {
        PhoneIp = newIp;
        SaveConfig();
    }

    public static void SaveDevicePreferences(string familyOverride, string customDeviceName)
    {
        DeviceFamilyOverride = familyOverride;
        CustomDeviceName = customDeviceName;
        SaveConfig();
    }

    public static void SaveDetectedDevice(string deviceName, string manufacturer, string model)
    {
        LastDeviceName = deviceName;
        LastManufacturer = manufacturer;
        LastModel = model;
        SaveConfig();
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

    public static string GetBaseUrl() => $"http://{PhoneIp}:{Port}";
}
