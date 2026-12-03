using System;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using PhoneToLinux.Core;

namespace phonetolinux.Services
{
    public record CallActionResult(bool Success, int StatusCode, string? ErrorMessage);

    /// <summary>
    /// Plugin responsible for managing phone calls (initiating, answering, and ending/rejecting calls)
    /// via HTTP GET requests (/call?number=..., /call?action=answer, /call?action=end|reject)
    /// with full URL encoding and 400/403/500 JSON error parsing.
    /// </summary>
    public class PhoneCallPlugin : IPhonePlugin
    {
        private readonly HttpClient _httpClient;

        public PhoneCallPlugin(HttpClient? httpClient = null)
        {
            _httpClient = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        }

        public string Endpoint => "/call";

        public string Execute(string queryParams)
        {
            if (string.IsNullOrWhiteSpace(queryParams))
            {
                return "{\"status\":\"PhoneCallPlugin active\"}";
            }

            try
            {
                if (queryParams.Contains("action=answer", StringComparison.OrdinalIgnoreCase))
                {
                    bool result = Task.Run(AnswerCallAsync).GetAwaiter().GetResult();
                    return JsonSerializer.Serialize(new { status = result ? "success" : "error", action = "answercall" });
                }

                if (queryParams.Contains("action=end", StringComparison.OrdinalIgnoreCase))
                {
                    bool result = Task.Run(EndCallAsync).GetAwaiter().GetResult();
                    return JsonSerializer.Serialize(new { status = result ? "success" : "error", action = "endcall" });
                }

                return JsonSerializer.Serialize(new { status = "PhoneCallPlugin active", query = queryParams });
            }
            catch (Exception ex)
            {
                return JsonSerializer.Serialize(new { status = "error", message = ex.Message });
            }
        }

        public Task<CallActionResult> StartCallWithStatusAsync(string phoneNumber)
        {
            if (string.IsNullOrWhiteSpace(phoneNumber) || string.IsNullOrWhiteSpace(PhoneConfig.PhoneIp))
            {
                return Task.FromResult(new CallActionResult(false, 0, "Brak numeru telefonu lub adresu IP urządzenia."));
            }

            string encodedNumber = Uri.EscapeDataString(phoneNumber.Trim());
            string url = $"{PhoneConfig.GetBaseUrl()}/call?number={encodedNumber}";
            return SendCallRequestAsync(url, "Nie udało się nawiązać połączenia");
        }

        public Task<CallActionResult> AnswerCallWithStatusAsync()
        {
            if (string.IsNullOrWhiteSpace(PhoneConfig.PhoneIp))
            {
                return Task.FromResult(new CallActionResult(false, 0, "Brak adresu IP telefonu."));
            }

            string url = $"{PhoneConfig.GetBaseUrl()}/call?action=answer";
            return SendCallRequestAsync(url, "Nie udało się odebrać połączenia");
        }

        public Task<CallActionResult> EndCallWithStatusAsync(bool isReject = false)
        {
            if (string.IsNullOrWhiteSpace(PhoneConfig.PhoneIp))
            {
                return Task.FromResult(new CallActionResult(false, 0, "Brak adresu IP telefonu."));
            }

            string action = isReject ? "reject" : "end";
            string url = $"{PhoneConfig.GetBaseUrl()}/call?action={action}";
            return SendCallRequestAsync(url, "Nie udało się zakończyć połączenia");
        }

        private async Task<CallActionResult> SendCallRequestAsync(string url, string failurePrefix)
        {
            try
            {
                Console.WriteLine($"[PhoneCallPlugin] GET {url}");
                using var response = await _httpClient.GetAsync(url);
                string body = await response.Content.ReadAsStringAsync();
                int statusCode = (int)response.StatusCode;

                bool? jsonSuccess = null;
                string? jsonError = NetworkErrorHelper.TryExtractJsonError(body);

                if (!string.IsNullOrWhiteSpace(body))
                {
                    try
                    {
                        using var doc = JsonDocument.Parse(body);
                        if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                            doc.RootElement.TryGetProperty("success", out var successProp) &&
                            (successProp.ValueKind == JsonValueKind.True || successProp.ValueKind == JsonValueKind.False))
                        {
                            jsonSuccess = successProp.GetBoolean();
                        }
                    }
                    catch
                    {
                        // Non-JSON payload
                    }
                }

                if (response.IsSuccessStatusCode && jsonSuccess != false)
                {
                    return new CallActionResult(true, statusCode, null);
                }

                string errorMsg = response.StatusCode switch
                {
                    HttpStatusCode.Forbidden => !string.IsNullOrWhiteSpace(jsonError)
                        ? $"Brak uprawnień telefonicznych na telefonie: {jsonError}"
                        : "Brak uprawnienia połączeń (CALL_PHONE / ANSWER_PHONE_CALLS) na telefonie.",
                    HttpStatusCode.BadRequest => !string.IsNullOrWhiteSpace(jsonError)
                        ? $"Nieprawidłowe żądanie połączenia: {jsonError}"
                        : "Nieprawidłowy numer telefonu lub akcja połączenia (HTTP 400).",
                    _ => !string.IsNullOrWhiteSpace(jsonError)
                        ? $"{failurePrefix}: {jsonError}"
                        : $"{failurePrefix} (HTTP {statusCode})."
                };

                Console.WriteLine($"[PhoneCallPlugin Error] HTTP {statusCode}: {errorMsg} | Raw: {body}");
                return new CallActionResult(false, statusCode, errorMsg);
            }
            catch (Exception ex)
            {
                string msg = NetworkErrorHelper.FormatConnectionError(failurePrefix, ex);
                Console.WriteLine($"[PhoneCallPlugin Error] {msg}");
                return new CallActionResult(false, 0, msg);
            }
        }

        public async Task<bool> StartCallAsync(string phoneNumber)
        {
            var res = await StartCallWithStatusAsync(phoneNumber);
            return res.Success;
        }

        public async Task<bool> EndCallAsync()
        {
            var res = await EndCallWithStatusAsync(isReject: false);
            return res.Success;
        }

        public async Task<bool> AnswerCallAsync()
        {
            var res = await AnswerCallWithStatusAsync();
            return res.Success;
        }
    }
}
