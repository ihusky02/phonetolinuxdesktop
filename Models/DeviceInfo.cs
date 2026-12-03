using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace phonetolinux.Models;

/// <summary>
/// Converts string or numeric JSON tokens safely to string so fields like
/// "androidVersion": "17" (or numeric 17) are always accepted without a fixed enum.
/// </summary>
public sealed class FlexibleStringConverter : JsonConverter<string?>
{
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return reader.TokenType switch
        {
            JsonTokenType.String => reader.GetString(),
            JsonTokenType.Number => reader.TryGetInt64(out long l) ? l.ToString() : reader.GetDouble().ToString(System.Globalization.CultureInfo.InvariantCulture),
            JsonTokenType.True => "true",
            JsonTokenType.False => "false",
            JsonTokenType.Null => null,
            _ => null
        };
    }

    public override void Write(Utf8JsonWriter writer, string? value, JsonSerializerOptions options)
    {
        if (value == null) writer.WriteNullValue();
        else writer.WriteStringValue(value);
    }
}

/// <summary>
/// Device metadata received from Android during POST /pair/ and GET /device/info.
/// Supports Fairphone 5 (FP5), Android 17+ ("17"), and nullable battery telemetry.
/// </summary>
public class DeviceInfo
{
    [JsonPropertyName("phoneIp")]
    public string? PhoneIp { get; set; }

    [JsonPropertyName("deviceName")]
    public string? DeviceName { get; set; }

    [JsonPropertyName("manufacturer")]
    public string? Manufacturer { get; set; }

    [JsonPropertyName("brand")]
    public string? Brand { get; set; }

    [JsonPropertyName("model")]
    public string? Model { get; set; }

    [JsonPropertyName("deviceCode")]
    public string? DeviceCode { get; set; }

    [JsonPropertyName("androidVersion")]
    [JsonConverter(typeof(FlexibleStringConverter))]
    public string? AndroidVersion { get; set; }

    [JsonPropertyName("batteryLevel")]
    public int? BatteryLevel { get; set; }

    [JsonPropertyName("isCharging")]
    public bool? IsCharging { get; set; }

    [JsonPropertyName("pairingSecret")]
    public string? PairingSecret { get; set; }

    /// <summary>
    /// True when the connected device is identified as a Fairphone 5 (FP5).
    /// </summary>
    [JsonIgnore]
    public bool IsFairphone5 =>
        string.Equals(Manufacturer?.Trim(), "Fairphone", StringComparison.OrdinalIgnoreCase) &&
        (string.Equals(Model?.Trim(), "FP5", StringComparison.OrdinalIgnoreCase) ||
         string.Equals(DeviceCode?.Trim(), "FP5", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Marketing name resolved from manufacturer/model/deviceCode.
    /// </summary>
    [JsonIgnore]
    public string MarketingName
    {
        get
        {
            if (IsFairphone5)
            {
                return "Fairphone 5";
            }

            string mfg = Manufacturer?.Trim() ?? Brand?.Trim() ?? string.Empty;
            string mdl = Model?.Trim() ?? DeviceCode?.Trim() ?? string.Empty;

            if (!string.IsNullOrEmpty(mfg) && !string.IsNullOrEmpty(mdl))
            {
                return mdl.StartsWith(mfg, StringComparison.OrdinalIgnoreCase)
                    ? mdl
                    : $"{mfg} {mdl}";
            }

            if (!string.IsNullOrEmpty(mdl)) return mdl;
            if (!string.IsNullOrEmpty(mfg)) return mfg;
            return "Telefon Android";
        }
    }

    /// <summary>
    /// Friendly display name shown in the sidebar hero card.
    /// Replaces generic "FP5" deviceName with "Fairphone 5".
    /// </summary>
    [JsonIgnore]
    public string DisplayName
    {
        get
        {
            string? customName = DeviceName?.Trim();
            if (IsFairphone5)
            {
                if (string.IsNullOrWhiteSpace(customName) ||
                    string.Equals(customName, "FP5", StringComparison.OrdinalIgnoreCase))
                {
                    return "Fairphone 5";
                }
                return customName;
            }

            if (!string.IsNullOrWhiteSpace(customName))
            {
                return customName;
            }

            return MarketingName;
        }
    }

    /// <summary>
    /// Subtitle summarizing model and Android version (e.g., "Fairphone 5 • Android 17").
    /// </summary>
    [JsonIgnore]
    public string Subtitle
    {
        get
        {
            string versionText = !string.IsNullOrWhiteSpace(AndroidVersion)
                ? $"Android {AndroidVersion.Trim()}"
                : string.Empty;

            bool showModel = !string.IsNullOrWhiteSpace(MarketingName) &&
                             !string.Equals(MarketingName, DisplayName, StringComparison.OrdinalIgnoreCase) &&
                             !string.Equals(MarketingName, "Telefon Android", StringComparison.OrdinalIgnoreCase);

            if (showModel && !string.IsNullOrEmpty(versionText))
            {
                return $"{MarketingName} • {versionText}";
            }

            if (showModel) return MarketingName;
            return versionText;
        }
    }

    /// <summary>
    /// Formatted battery percentage string, or empty string when batteryLevel is null.
    /// </summary>
    [JsonIgnore]
    public string BatteryText
    {
        get
        {
            if (!BatteryLevel.HasValue) return string.Empty;
            int clamped = Math.Clamp(BatteryLevel.Value, 0, 100);
            return IsCharging == true ? $"{clamped}% (ładowanie)" : $"{clamped}%";
        }
    }
}
