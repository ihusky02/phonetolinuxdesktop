using System;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using phonetolinux.Models;

namespace phonetolinux.Services;

/// <summary>
/// Fetches live device metadata (model, Android version, battery level, charging state)
/// from GET http://&lt;phone_ip&gt;:5000/device/info and parses paired_device.dat payloads.
/// </summary>
public class DeviceInfoService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };

    private readonly HttpClient _httpClient;

    public DeviceInfoService(HttpClient? httpClient = null)
    {
        _httpClient = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
    }

    public static DeviceInfo? ParseDeviceInfoJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;

        try
        {
            return JsonSerializer.Deserialize<DeviceInfo>(json, JsonOptions);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[DeviceInfo] JSON parse error: {ex.Message}");
            return null;
        }
    }

    public async Task<(DeviceInfo? Info, string? ErrorMessage)> GetDeviceInfoAsync(string? phoneIp = null)
    {
        string targetIp = !string.IsNullOrWhiteSpace(phoneIp) ? phoneIp.Trim() : PhoneConfig.PhoneIp;
        if (string.IsNullOrWhiteSpace(targetIp))
        {
            return (null, null);
        }

        try
        {
            string url = $"http://{targetIp}:{PhoneConfig.Port}/device/info";
            using var response = await _httpClient.GetAsync(url);
            string body = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
            {
                string? err = NetworkErrorHelper.TryExtractJsonError(body);
                return (null, err ?? $"HTTP {(int)response.StatusCode}");
            }

            var info = JsonSerializer.Deserialize<DeviceInfo>(body, JsonOptions);
            if (info != null && string.IsNullOrWhiteSpace(info.PhoneIp))
            {
                info.PhoneIp = targetIp;
            }

            return (info, null);
        }
        catch (Exception ex)
        {
            string msg = NetworkErrorHelper.FormatConnectionError("Nie udało się pobrać informacji o telefonie", ex);
            Console.WriteLine($"[DeviceInfo] {msg}");
            return (null, msg);
        }
    }
}
