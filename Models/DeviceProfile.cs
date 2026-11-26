using System.Collections.Generic;
using System.Text.Json.Serialization;
using Avalonia.Media;

namespace phonetolinux.Models;

/// <summary>
/// Data Transfer Object received from Android GET /device/info or pairing payload.
/// </summary>
public class DeviceInfoDto
{
    [JsonPropertyName("deviceName")]
    public string DeviceName { get; set; } = string.Empty;

    [JsonPropertyName("manufacturer")]
    public string Manufacturer { get; set; } = string.Empty;

    [JsonPropertyName("brand")]
    public string Brand { get; set; } = string.Empty;

    [JsonPropertyName("model")]
    public string Model { get; set; } = string.Empty;

    [JsonPropertyName("deviceCode")]
    public string DeviceCode { get; set; } = string.Empty;

    [JsonPropertyName("androidVersion")]
    public string AndroidVersion { get; set; } = string.Empty;

    [JsonPropertyName("batteryLevel")]
    public int? BatteryLevel { get; set; }

    [JsonPropertyName("isCharging")]
    public bool IsCharging { get; set; }
}

/// <summary>
/// Represents a selectable device visual style option in Settings.
/// </summary>
public class DeviceFamilyOption
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "auto";

    [JsonPropertyName("label")]
    public string Label { get; set; } = string.Empty;

    [JsonPropertyName("asset")]
    public string Asset { get; set; } = "android_generic.png";

    public override string ToString() => Label;
}

/// <summary>
/// Represents a wildcard pattern rule mapping a raw Android model string to a marketing name and asset.
/// </summary>
public class DeviceModelRule
{
    [JsonPropertyName("pattern")]
    public string Pattern { get; set; } = string.Empty;

    [JsonPropertyName("marketingName")]
    public string MarketingName { get; set; } = string.Empty;

    [JsonPropertyName("asset")]
    public string Asset { get; set; } = "android_generic.png";
}

/// <summary>
/// Root schema for Assets/Devices/devices.json catalog.
/// </summary>
public class DeviceCatalog
{
    [JsonPropertyName("defaultAsset")]
    public string DefaultAsset { get; set; } = "android_generic.png";

    [JsonPropertyName("families")]
    public List<DeviceFamilyOption> Families { get; set; } = new();

    [JsonPropertyName("modelRules")]
    public List<DeviceModelRule> ModelRules { get; set; } = new();

    [JsonPropertyName("manufacturerRules")]
    public Dictionary<string, string> ManufacturerRules { get; set; } = new();
}

/// <summary>
/// Resolved runtime profile for the currently connected phone, including display metadata and image.
/// </summary>
public class ResolvedDeviceProfile
{
    public string DisplayName { get; set; } = "Telefon Android";
    public string Subtitle { get; set; } = string.Empty;
    public string Manufacturer { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;
    public string AndroidVersion { get; set; } = string.Empty;
    public int? BatteryLevel { get; set; }
    public bool IsCharging { get; set; }
    public string AssetFileName { get; set; } = "android_generic.png";
    public IImage? DeviceImage { get; set; }
}
