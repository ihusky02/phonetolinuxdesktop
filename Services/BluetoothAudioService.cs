using System;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;

namespace phonetolinux.Services;

public record BluetoothAudioResult(bool Success, int StatusCode, string Message, bool IsBluetoothConnectedLocally);

/// <summary>
/// Manages Android 12-17 Bluetooth call audio routing via GET /bluetooth_audio?state=on|off
/// (using Android AudioManager.setCommunicationDevice supporting HFP/SCO and LE Audio)
/// and inspects/prepares local Linux BlueZ / PipeWire HFP audio-gateway state.
/// </summary>
public class BluetoothAudioService
{
    private readonly HttpClient _httpClient;

    public BluetoothAudioService(HttpClient? httpClient = null)
    {
        _httpClient = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
    }

    /// <summary>
    /// Checks whether the Linux host currently reports a connected Bluetooth audio/HFP device
    /// using BlueZ D-Bus (gdbus), bluetoothctl, or PipeWire/PulseAudio (pactl).
    /// Fails gracefully in restricted sandboxes without crashing.
    /// </summary>
    public async Task<bool> CheckLocalBluetoothConnectedAsync()
    {
        // 1. Check via BlueZ D-Bus (works both natively and inside Snap when bluez plug is connected)
        try
        {
            string dbusOutput = await RunQuickCommandAsync(
                "gdbus",
                "call --system --dest org.bluez --object-path / --method org.freedesktop.DBus.ObjectManager.GetManagedObjects",
                1500);

            if (!string.IsNullOrWhiteSpace(dbusOutput) &&
                dbusOutput.Contains("'Connected': <true>", StringComparison.OrdinalIgnoreCase) &&
                (dbusOutput.Contains("0000111f", StringComparison.OrdinalIgnoreCase) ||
                 dbusOutput.Contains("0000110a", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
        }
        catch { }

        // 2. Fallback: bluetoothctl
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

        // 3. Fallback: PipeWire / PulseAudio bluez card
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
    /// Ensures any connected phone BlueZ PipeWire card is switched to 'audio-gateway' profile
    /// if it is currently 'off', so HFP SCO call audio can flow to desktop speakers/mic.
    /// </summary>
    public async Task EnsureLocalAudioGatewayReadyAsync()
    {
        try
        {
            string cardsOutput = await RunQuickCommandAsync("pactl", "list cards", 1500);
            if (string.IsNullOrWhiteSpace(cardsOutput)) return;

            string? currentCard = null;
            bool hasAudioGatewayProfile = false;
            bool isProfileOff = false;

            foreach (string rawLine in cardsOutput.Split('\n'))
            {
                string line = rawLine.Trim();
                if (line.StartsWith("Name:", StringComparison.OrdinalIgnoreCase) ||
                    line.StartsWith("Nazwa:", StringComparison.OrdinalIgnoreCase))
                {
                    if (!string.IsNullOrEmpty(currentCard) && hasAudioGatewayProfile && isProfileOff)
                    {
                        Console.WriteLine($"[BluetoothAudio] Switching PipeWire card {currentCard} from off -> audio-gateway");
                        await RunQuickCommandAsync("pactl", $"set-card-profile {currentCard} audio-gateway", 1500);
                    }

                    string cardName = line.Split(':', 2).LastOrDefault()?.Trim() ?? string.Empty;
                    currentCard = cardName.StartsWith("bluez_card.", StringComparison.OrdinalIgnoreCase) ? cardName : null;
                    hasAudioGatewayProfile = false;
                    isProfileOff = false;
                }
                else if (currentCard != null)
                {
                    if (line.StartsWith("audio-gateway:", StringComparison.OrdinalIgnoreCase))
                    {
                        hasAudioGatewayProfile = true;
                    }
                    else if ((line.StartsWith("Active Profile:", StringComparison.OrdinalIgnoreCase) ||
                              line.StartsWith("Aktywny profil:", StringComparison.OrdinalIgnoreCase)) &&
                             line.EndsWith("off", StringComparison.OrdinalIgnoreCase))
                    {
                        isProfileOff = true;
                    }
                }
            }

            if (!string.IsNullOrEmpty(currentCard) && hasAudioGatewayProfile && isProfileOff)
            {
                Console.WriteLine($"[BluetoothAudio] Switching PipeWire card {currentCard} from off -> audio-gateway");
                await RunQuickCommandAsync("pactl", $"set-card-profile {currentCard} audio-gateway", 1500);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[BluetoothAudio] Local PipeWire profile check skipped: {ex.Message}");
        }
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

        if (enable)
        {
            await EnsureLocalAudioGatewayReadyAsync();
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
                    ? "Przekierowano dźwięk rozmowy przez Bluetooth (HFP / LE Audio)."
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
                    "Połącz telefon z komputerem przez Bluetooth (profil Hands-Free HFP / LE Audio) i włącz w telefonie opcję „Dźwięk połączeń” dla tego komputera.",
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
