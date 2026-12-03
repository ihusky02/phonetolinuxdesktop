using System;
using System.Net.Http;
using System.Threading.Tasks;
using PhoneToLinux.Core;

namespace phonetolinux.Services
{
    public class CallsPlugin : IPhonePlugin
    {
        private readonly HttpClient _httpClient;

        public CallsPlugin(HttpClient? httpClient = null)
        {
            _httpClient = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        }

        public string Endpoint => "/call";

        public string Execute(string queryParams)
        {
            return "{\"status\":\"CallsPlugin active\"}";
        }

        public async Task<bool> MakeCallAsync(string phoneNumber)
        {
            if (string.IsNullOrWhiteSpace(phoneNumber) || string.IsNullOrWhiteSpace(PhoneConfig.PhoneIp))
                return false;

            try
            {
                string encodedNumber = Uri.EscapeDataString(phoneNumber.Trim());
                string url = $"{PhoneConfig.GetBaseUrl()}/call?number={encodedNumber}";

                using var response = await _httpClient.GetAsync(url);
                if (!response.IsSuccessStatusCode)
                {
                    string body = await response.Content.ReadAsStringAsync();
                    Console.WriteLine($"[CALLS ERROR] HTTP {(int)response.StatusCode}: {NetworkErrorHelper.TryExtractJsonError(body) ?? body}");
                }

                return response.IsSuccessStatusCode;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[CALLS ERROR] {NetworkErrorHelper.FormatConnectionError("Failed to initiate call", ex)}");
                return false;
            }
        }

        public async Task<bool> EndCallAsync()
        {
            if (string.IsNullOrWhiteSpace(PhoneConfig.PhoneIp))
                return false;

            try
            {
                string url = $"{PhoneConfig.GetBaseUrl()}/call?action=end";
                using var response = await _httpClient.GetAsync(url);
                if (!response.IsSuccessStatusCode)
                {
                    string body = await response.Content.ReadAsStringAsync();
                    Console.WriteLine($"[CALLS ERROR] HTTP {(int)response.StatusCode}: {NetworkErrorHelper.TryExtractJsonError(body) ?? body}");
                }

                return response.IsSuccessStatusCode;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[CALLS ERROR] {NetworkErrorHelper.FormatConnectionError("Failed to end call", ex)}");
                return false;
            }
        }
    }
}
