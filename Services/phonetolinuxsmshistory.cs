using phonetolinux.Models;
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;

namespace phonetolinux.Services
{
    public class phonetolinuxsmshistory
    {
        private static readonly HttpClient _httpClient = new() { Timeout = TimeSpan.FromSeconds(5) };
        private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

        private string GetBaseUrl() => PhoneConfig.GetBaseUrl();

        public async Task<List<ChatMessageItem>> GetChatHistoryFromServerAsync(string phoneNumber)
        {
            if (string.IsNullOrWhiteSpace(phoneNumber) || string.IsNullOrWhiteSpace(PhoneConfig.PhoneIp))
            {
                return new List<ChatMessageItem>();
            }

            try
            {
                string encodedNumber = Uri.EscapeDataString(phoneNumber.Trim());
                string url = $"{GetBaseUrl()}/chathistory?number={encodedNumber}";

                using var response = await _httpClient.GetAsync(url);
                if (response.IsSuccessStatusCode)
                {
                    string json = await response.Content.ReadAsStringAsync();
                    return JsonSerializer.Deserialize<List<ChatMessageItem>>(json, JsonOptions) ?? new List<ChatMessageItem>();
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Błąd pobierania historii SMS z telefonu: {ex.Message}");
            }

            return new List<ChatMessageItem>();
        }
    }
}
