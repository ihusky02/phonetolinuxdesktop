using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using phonetolinux.Models;
using PhoneToLinux.Core;

namespace phonetolinux.Services
{
    /// <summary>
    /// Plugin responsible for fetching SMS conversation history for a specific phone number
    /// from the mobile server via HTTP GET /chathistory?number=&lt;encoded&gt;.
    /// </summary>
    public class SmsHistoryPlugin : IPhonePlugin
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        private readonly HttpClient _httpClient;

        public SmsHistoryPlugin(HttpClient? httpClient = null)
        {
            _httpClient = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        }

        public string Endpoint => "/chathistory";

        public string Execute(string queryParams)
        {
            return JsonSerializer.Serialize(new { status = "SmsHistoryPlugin active", query = queryParams });
        }

        public async Task<List<ChatMessageItem>> GetChatHistoryFromServerAsync(string phoneNumber)
        {
            if (string.IsNullOrWhiteSpace(phoneNumber) || string.IsNullOrWhiteSpace(PhoneConfig.PhoneIp))
            {
                return new List<ChatMessageItem>();
            }

            try
            {
                string encodedNumber = Uri.EscapeDataString(phoneNumber.Trim());
                string url = $"{PhoneConfig.GetBaseUrl()}/chathistory?number={encodedNumber}";

                using var response = await _httpClient.GetAsync(url);
                if (!response.IsSuccessStatusCode)
                {
                    Console.WriteLine($"[HISTORY ERROR] HTTP {(int)response.StatusCode} for '{phoneNumber}'");
                    return new List<ChatMessageItem>();
                }

                string json = await response.Content.ReadAsStringAsync();
                return JsonSerializer.Deserialize<List<ChatMessageItem>>(json, JsonOptions)
                       ?? new List<ChatMessageItem>();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[HISTORY ERROR] Failed to fetch history for '{phoneNumber}': {ex.Message}");
                return new List<ChatMessageItem>();
            }
        }
    }
}
