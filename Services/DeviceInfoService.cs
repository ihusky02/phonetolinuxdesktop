using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using phonetolinux.Models;

namespace phonetolinux.Services;

/// <summary>
/// Resolves connected Android device identity (from /device/info, pairing payload, or cached config)
/// and maps it to a cohesive local device illustration via Assets/Devices/devices.json.
/// </summary>
public class DeviceInfoService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static readonly Dictionary<string, IImage> ImageCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly HttpClient _httpClient;
    private readonly DeviceCatalog _catalog;

    public DeviceInfoService(HttpClient? httpClient = null)
    {
        _httpClient = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
        _catalog = LoadCatalog();
    }

    /// <summary>
    /// Returns all available device graphic family options (starting with "auto") for the Settings picker.
    /// </summary>
    public List<DeviceFamilyOption> GetFamilyOptions()
    {
        return _catalog.Families.Count > 0
            ? _catalog.Families
            : new List<DeviceFamilyOption>
            {
                new() { Id = "auto", Label = "Automatycznie (wykryj z telefonu)", Asset = "android_generic.png" },
                new() { Id = "android_generic", Label = "Klasyczny smartfon Android", Asset = "android_generic.png" }
            };
    }

    /// <summary>
    /// Queries the Android companion app's GET /device/info endpoint.
    /// Returns null silently if the endpoint is unavailable or times out.
    /// </summary>
    public async Task<DeviceInfoDto?> FetchFromPhoneAsync(string phoneIp, int port = 5000)
    {
        if (string.IsNullOrWhiteSpace(phoneIp)) return null;

        try
        {
            using var cts = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(2.5));
            string url = $"http://{phoneIp}:{port}/device/info";
            using var response = await _httpClient.GetAsync(url, cts.Token);

            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            string json = await response.Content.ReadAsStringAsync(cts.Token);
            if (string.IsNullOrWhiteSpace(json)) return null;

            return JsonSerializer.Deserialize<DeviceInfoDto>(json, JsonOptions);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[DeviceInfo] /device/info unavailable ({ex.Message}) — falling back to cached/default profile.");
            return null;
        }
    }

    /// <summary>
    /// Extracts optional device identity fields from the decrypted paired_device.dat JSON payload.
    /// </summary>
    public DeviceInfoDto? ParseFromPairingPayload(string decryptedJson)
    {
        if (string.IsNullOrWhiteSpace(decryptedJson)) return null;

        try
        {
            var dto = JsonSerializer.Deserialize<DeviceInfoDto>(decryptedJson, JsonOptions);
            if (dto != null &&
                (!string.IsNullOrWhiteSpace(dto.DeviceName) ||
                 !string.IsNullOrWhiteSpace(dto.Model) ||
                 !string.IsNullOrWhiteSpace(dto.Manufacturer)))
            {
                return dto;
            }
        }
        catch { }

        return null;
    }

    /// <summary>
    /// Builds a ResolvedDeviceProfile using a 4-tier matching cascade:
    /// 1) Manual override, 2) Exact/wildcard model rules, 3) Manufacturer/brand rules, 4) Generic Android fallback.
    /// </summary>
    public ResolvedDeviceProfile ResolveProfile(DeviceInfoDto? info, string? familyOverride = null, string? customName = null)
    {
        string rawModel = info?.Model?.Trim() ?? string.Empty;
        string rawName = info?.DeviceName?.Trim() ?? string.Empty;
        string rawManufacturer = info?.Manufacturer?.Trim() ?? string.Empty;
        string rawBrand = info?.Brand?.Trim() ?? string.Empty;

        string matchedAsset = _catalog.DefaultAsset;
        string marketingName = string.Empty;

        // Tier 2: Model / name wildcard pattern rules
        DeviceModelRule? matchedRule = FindMatchingModelRule(rawModel) ?? FindMatchingModelRule(rawName);
        if (matchedRule != null)
        {
            matchedAsset = matchedRule.Asset;
            marketingName = matchedRule.MarketingName;
        }
        else
        {
            // Tier 3: Manufacturer / brand rules
            string? mfgAsset = FindManufacturerAsset(rawManufacturer) ?? FindManufacturerAsset(rawBrand);
            if (!string.IsNullOrWhiteSpace(mfgAsset))
            {
                matchedAsset = mfgAsset;
            }
        }

        // Tier 1: Manual family override takes highest visual priority when explicitly set
        if (!string.IsNullOrWhiteSpace(familyOverride) &&
            !string.Equals(familyOverride, "auto", StringComparison.OrdinalIgnoreCase))
        {
            var overrideFamily = _catalog.Families.FirstOrDefault(
                f => string.Equals(f.Id, familyOverride, StringComparison.OrdinalIgnoreCase));
            if (overrideFamily != null)
            {
                matchedAsset = overrideFamily.Asset;
            }
        }

        // Resolve human-friendly display name
        string displayName = ResolveDisplayName(customName, rawName, marketingName, rawManufacturer, rawModel);

        // Build optional subtitle (e.g. "Android 15" or model code)
        string subtitle = string.Empty;
        if (!string.IsNullOrWhiteSpace(info?.AndroidVersion))
        {
            subtitle = $"Android {info.AndroidVersion}";
        }
        else if (!string.IsNullOrWhiteSpace(rawModel) &&
                 !string.Equals(rawModel, displayName, StringComparison.OrdinalIgnoreCase))
        {
            subtitle = rawModel;
        }

        return new ResolvedDeviceProfile
        {
            DisplayName = displayName,
            Subtitle = subtitle,
            Manufacturer = rawManufacturer,
            Model = rawModel,
            AndroidVersion = info?.AndroidVersion ?? string.Empty,
            BatteryLevel = info?.BatteryLevel,
            IsCharging = info?.IsCharging ?? false,
            AssetFileName = matchedAsset,
            DeviceImage = LoadDeviceImage(matchedAsset)
        };
    }

    private static string ResolveDisplayName(
        string? customName,
        string rawName,
        string marketingName,
        string rawManufacturer,
        string rawModel)
    {
        if (!string.IsNullOrWhiteSpace(customName))
        {
            return customName.Trim();
        }

        // Prefer marketing name if the phone only reported a cryptic model code (e.g. SM-S928B)
        if (!string.IsNullOrWhiteSpace(marketingName) &&
            (string.IsNullOrWhiteSpace(rawName) || string.Equals(rawName, rawModel, StringComparison.OrdinalIgnoreCase)))
        {
            return marketingName;
        }

        if (!string.IsNullOrWhiteSpace(rawName))
        {
            return rawName;
        }

        if (!string.IsNullOrWhiteSpace(marketingName))
        {
            return marketingName;
        }

        if (!string.IsNullOrWhiteSpace(rawManufacturer) && !string.IsNullOrWhiteSpace(rawModel))
        {
            if (rawModel.StartsWith(rawManufacturer, StringComparison.OrdinalIgnoreCase))
            {
                return rawModel;
            }
            string formattedMfg = char.ToUpperInvariant(rawManufacturer[0]) + rawManufacturer[1..].ToLowerInvariant();
            return $"{formattedMfg} {rawModel}";
        }

        if (!string.IsNullOrWhiteSpace(rawModel))
        {
            return rawModel;
        }

        return "Telefon Android";
    }

    private DeviceModelRule? FindMatchingModelRule(string candidate)
    {
        if (string.IsNullOrWhiteSpace(candidate)) return null;

        foreach (var rule in _catalog.ModelRules)
        {
            if (string.IsNullOrWhiteSpace(rule.Pattern)) continue;
            if (WildcardMatch(candidate, rule.Pattern))
            {
                return rule;
            }
        }

        return null;
    }

    private string? FindManufacturerAsset(string manufacturer)
    {
        if (string.IsNullOrWhiteSpace(manufacturer)) return null;
        string key = manufacturer.Trim().ToLowerInvariant();

        foreach (var kvp in _catalog.ManufacturerRules)
        {
            if (key.Contains(kvp.Key.ToLowerInvariant()))
            {
                return kvp.Value;
            }
        }

        return null;
    }

    private static bool WildcardMatch(string input, string pattern)
    {
        string regexPattern = "^" + Regex.Escape(pattern).Replace("\\*", ".*").Replace("\\?", ".") + "$";
        return Regex.IsMatch(input.Trim(), regexPattern, RegexOptions.IgnoreCase);
    }

    /// <summary>
    /// Loads and caches an embedded Avalonia PNG asset from Assets/Devices/.
    /// </summary>
    public static IImage? LoadDeviceImage(string assetFileName)
    {
        string file = string.IsNullOrWhiteSpace(assetFileName) ? "android_generic.png" : assetFileName;

        if (ImageCache.TryGetValue(file, out var cached))
        {
            return cached;
        }

        try
        {
            var uri = new Uri($"avares://phonetolinux/Assets/Devices/{file}");
            using var stream = AssetLoader.Open(uri);
            var bitmap = new Bitmap(stream);
            ImageCache[file] = bitmap;
            return bitmap;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[DeviceInfo] Failed to load device asset '{file}': {ex.Message}");
            return null;
        }
    }

    private static DeviceCatalog LoadCatalog()
    {
        try
        {
            var uri = new Uri("avares://phonetolinux/Assets/Devices/devices.json");
            using var stream = AssetLoader.Open(uri);
            using var reader = new StreamReader(stream);
            string json = reader.ReadToEnd();
            var catalog = JsonSerializer.Deserialize<DeviceCatalog>(json, JsonOptions);
            if (catalog != null)
            {
                return catalog;
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[DeviceInfo] Failed to load devices.json catalog: {ex.Message}");
        }

        return new DeviceCatalog();
    }
}
