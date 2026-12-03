using System;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;

namespace phonetolinux.Services;

public record BluetoothAudioResult(bool Success, int StatusCode, string Message, bool IsBluetoothConnectedLocally);

/// <summary>
/// Manages Android 12-17 Bluetooth call audio routing via GET /bluetooth_audio?state=on|off
/// (using Android AudioManager.setCommunicationDevice supporting HFP/SCO and LE Audio)
/// and inspects local Linux BlueZ / PipeWire connection state.
/// </summary>
public class BluetoothAudioService
{
    private readonly HttpClient _httpClient;

    public BluetoothAudioService(HttpClient? httpClient = null)
    {
        _httpClient = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
    }

    /// <summary>
    /// Checks whether the Linux host currently reports any connected Bluetooth device (BlueZ)
    /// or active Bluetooth audio card (PipeWire/PulseAudio). Fails gracefully if tools are absent.
    /// </summary>
    public async Task<bool> CheckLocalBluetoothConnectedAsync()
    {
        try
        {
            string btOutput = await RunQuickCommandAsync("bluetoothctl", "devices Connected", 1200);
            if (!string.IsNullOrWhiteSpace(btOutput) &&
                btOutput.Contains("Device ", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        catch { }

        try
        {
            string pactlOutput = await RunQuickCommandAsync("pactl", "list cards short", 1200);
            if (!string.IsNullOrWhiteSpace(pactlOutput) &&
                pactlOutput.Contains("bluez_card", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        catch { }

        return false;
    }

    /// <summary>
    /// Enables or disables Bluetooth call audio routing on the Android phone.
    /// Handles 200 OK, 403 Forbidden (BLUETOOTH_CONNECT missing), 404 Not Found
    /// (no HFP/LE Audio device connected), and 500 Internal Server Error.
    /// </summary>
    public async Task<BluetoothAudioResult> SetBluetoothAudioAsync(bool enable)
    {
        if (string.IsNullOrWhiteSpace(PhoneConfig.PhoneIp))
        {
            return new BluetoothAudioResult(false, 0, "Brak adresu IP telefonu.", false);
        }

        bool localBtConnected = await CheckLocalBluetoothConnectedAsync();
        string state = enable ? "on" : "off";
        string url = $"{PhoneConfig.GetBaseUrl()}/bluetooth_audio?state={state}";

        try
        {
            Console.WriteLine($"[BluetoothAudio] GET {url} (localBT={localBtConnected})");
            using var response = await _httpClient.GetAsync(url);
            string body = await response.Content.ReadAsStringAsync();
            int statusCode = (int)response.StatusCode;
            string? serverMessage = NetworkErrorHelper.TryExtractJsonError(body);

            Console.WriteLine($"[BluetoothAudio] HTTP {statusCode}: {body}");

            if (response.IsSuccessStatusCode)
            {
                string okMsg = enable
                    ? "Przekierowano dźwięk rozmowy przez Bluetooth."
                    : "Wyłączono przekierowanie dźwięku przez Bluetooth.";
                return new BluetoothAudioResult(true, statusCode, okMsg, localBtConnected);
            }

            if (response.StatusCode == HttpStatusCode.Forbidden)
            {
                return new BluetoothAudioResult(
                    false,
                    statusCode,
                    "Brak uprawnienia BLUETOOTH_CONNECT na telefonie. Przyznaj aplikacji PhoneToLinux uprawnienie Bluetooth (Urządzenia w pobliżu) w ustawieniach Androida.",
                    localBtConnected);
            }

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return new BluetoothAudioResult(
                    false,
                    statusCode,
                    "Połącz telefon z komputerem przez Bluetooth (profil Hands-Free HFP / LE Audio), aby przekierować dźwięk rozmowy.",
                    false);
            }

            string errMsg = !string.IsNullOrWhiteSpace(serverMessage)
                ? $"Błąd audio Bluetooth: {serverMessage}"
                : $"Nie udało się przełączyć audio Bluetooth (HTTP {statusCode}).";

            return new BluetoothAudioResult(false, statusCode, errMsg, localBtConnected);
        }
        catch (Exception ex)
        {
            string msg = NetworkErrorHelper.FormatConnectionError("Błąd przełączania audio Bluetooth", ex);
            Console.WriteLine($"[BluetoothAudio Error] {msg}");
            return new BluetoothAudioResult(false, 0, msg, localBtConnected);
        }
    }

    private static async Task<string> RunQuickCommandAsync(string fileName, string arguments, int timeoutMs)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using var process = Process.Start(psi);
            if (process == null) return string.Empty;

            var outputTask = process.StandardOutput.ReadToEndAsync();
            var completed = await Task.WhenAny(outputTask, Task.Delay(timeoutMs));
            if (completed == outputTask)
            {
                return await outputTask;
            }

            try { process.Kill(entireProcessTree: true); } catch { }
        }
        catch
        {
            // Binary unavailable or blocked by sandbox
        }

        return string.Empty;
    }
}
