using System;
using System.Net.Http;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading.Tasks;

namespace phonetolinux.Services;

/// <summary>
/// Shared helper for user-facing network diagnostics (including Android 17 / LineageOS 24
/// ACCESS_LOCAL_NETWORK guidance on connection timeouts) and JSON error payload parsing.
/// </summary>
public static class NetworkErrorHelper
{
    public const string Android17LocalNetworkHint =
        "Sprawdź, czy telefon i komputer są w tej samej sieci Wi-Fi oraz czy aplikacja PhoneToLinux ma przyznane uprawnienie 'Sieć lokalna (LAN)' (Android 17 / LineageOS 24).";

    public static bool IsTimeoutOrUnreachable(Exception ex)
    {
        if (ex is TaskCanceledException || ex is TimeoutException)
            return true;

        if (ex is HttpRequestException httpEx)
        {
            if (httpEx.InnerException is SocketException || httpEx.InnerException is TaskCanceledException)
                return true;
        }

        if (ex is SocketException)
            return true;

        return false;
    }

    public static string FormatConnectionError(string operationDescription, Exception ex)
    {
        if (IsTimeoutOrUnreachable(ex))
        {
            return $"{operationDescription}: przekroczono czas połączenia z telefonem. {Android17LocalNetworkHint}";
        }

        return $"{operationDescription}: {ex.Message}";
    }

    /// <summary>
    /// Extracts "error" or "message" string from a JSON error response body when present.
    /// </summary>
    public static string? TryExtractJsonError(string? responseBody)
    {
        if (string.IsNullOrWhiteSpace(responseBody))
            return null;

        try
        {
            using var doc = JsonDocument.Parse(responseBody);
            if (doc.RootElement.ValueKind == JsonValueKind.Object)
            {
                if (doc.RootElement.TryGetProperty("error", out var errProp) && errProp.ValueKind == JsonValueKind.String)
                {
                    return errProp.GetString();
                }

                if (doc.RootElement.TryGetProperty("message", out var msgProp) && msgProp.ValueKind == JsonValueKind.String)
                {
                    return msgProp.GetString();
                }
            }
        }
        catch
        {
            // Non-JSON error body; ignore parse failure
        }

        return null;
    }
}
