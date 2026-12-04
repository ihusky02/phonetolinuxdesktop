using System;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using PhoneToLinux.Core;

namespace phonetolinux.Services
{
    public record SmsSendResult(bool Success, string? ErrorMessage);

    /// <summary>
    /// Plugin responsible for dispatching outgoing SMS messages via HTTP GET requests
    /// with full RFC 3986 URL encoding (+ -> %2B, UTF-8 Polish characters and emoji).
    /// </summary>
    public class SmsPlugin : IPhonePlugin
    {
        private readonly HttpClient _httpClient;

        public SmsPlugin(HttpClient? httpClient = null)
        {
            _httpClient = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        }

        public string Endpoint => "/send_sms";

        public string Execute(string queryParams)
        {
            if (string.IsNullOrWhiteSpace(queryParams))
            {
                return "{\"status\":\"SmsPlugin active\"}";
            }

            return JsonSerializer.Serialize(new { status = "SmsPlugin active", query = queryParams });
        }

        public async Task<SmsSendResult> SendSmsWithStatusAsync(string phoneNumber, string message)
        {
            if (string.IsNullOrWhiteSpace(phoneNumber) || string.IsNullOrWhiteSpace(message) || string.IsNullOrWhiteSpace(PhoneConfig.PhoneIp))
            {
                return new SmsSendResult(false, "Brak numeru odbiorcy, treści wiadomości lub adresu IP telefonu.");
            }

            try
            {
                string encodedNumber = Uri.EscapeDataString(phoneNumber.Trim());
                string encodedMessage = Uri.EscapeDataString(message.Trim());

                string url = $"{PhoneConfig.GetBaseUrl()}/send_sms?number={encodedNumber}&message={encodedMessage}";
                Console.WriteLine($"[SMS] Dispatching request to phone: {url}");

                using var response = await _httpClient.GetAsync(url);
                string responseBody = await response.Content.ReadAsStringAsync();

                Console.WriteLine($"[SMS] Response status: {(int)response.StatusCode}, Body: {responseBody}");

                if (response.StatusCode == HttpStatusCode.Forbidden)
                {
                    string? err = NetworkErrorHelper.TryExtractJsonError(responseBody);
                    return new SmsSendResult(false, err ?? "Brak uprawnienia SEND_SMS na telefonie.");
                }

                if (!response.IsSuccessStatusCode)
                {
                    string? err = NetworkErrorHelper.TryExtractJsonError(responseBody);
                    return new SmsSendResult(false, err ?? $"Błąd wysyłania SMS (HTTP {(int)response.StatusCode}).");
                }

                if (!string.IsNullOrWhiteSpace(responseBody))
                {
                    try
                    {
                        using var jsonDoc = JsonDocument.Parse(responseBody);
                        if (jsonDoc.RootElement.ValueKind == JsonValueKind.Object)
                        {
                            if (jsonDoc.RootElement.TryGetProperty("success", out var successProp) &&
                                successProp.ValueKind == JsonValueKind.False)
                            {
                                return new SmsSendResult(false, NetworkErrorHelper.TryExtractJsonError(responseBody) ?? "Nie udało się wysłać wiadomości SMS.");
                            }

                            if (jsonDoc.RootElement.TryGetProperty("status", out var statusProp) &&
                                statusProp.ValueKind == JsonValueKind.String)
                            {
                                string statusVal = statusProp.GetString()?.Trim() ?? string.Empty;
                                bool explicitlyFailed =
                                    statusVal.Equals("error", StringComparison.OrdinalIgnoreCase) ||
                                    statusVal.Equals("failed", StringComparison.OrdinalIgnoreCase) ||
                                    statusVal.Equals("fail", StringComparison.OrdinalIgnoreCase);

                                if (explicitlyFailed)
                                {
                                    return new SmsSendResult(false, NetworkErrorHelper.TryExtractJsonError(responseBody) ?? "Nie udało się wysłać wiadomości SMS.");
                                }
                            }
                        }
                    }
                    catch
                    {
                        // Plain text 200 OK
                    }
                }

                return new SmsSendResult(true, null);
            }
            catch (Exception ex)
            {
                string msg = NetworkErrorHelper.FormatConnectionError("Nie udało się wysłać wiadomości SMS", ex);
                Console.WriteLine($"[SMS ERROR] {msg}");
                return new SmsSendResult(false, msg);
            }
        }

        public async Task<bool> SendSmsAsync(string phoneNumber, string message)
        {
            var res = await SendSmsWithStatusAsync(phoneNumber, message);
            return res.Success;
        }
    }
}
