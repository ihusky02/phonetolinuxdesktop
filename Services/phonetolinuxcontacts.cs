using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace phonetolinux.Services
{
    public class PhoneContact
    {
        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("phone")]
        public string PhoneNumber { get; set; } = string.Empty;
    }

    public class PhonetoLinuxContacts
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        private readonly HttpClient _httpClient;

        public PhonetoLinuxContacts()
        {
            _httpClient = new HttpClient
            {
                Timeout = TimeSpan.FromSeconds(5)
            };
        }

        private string GetBaseUrl() => PhoneConfig.GetBaseUrl();

        public async Task<List<PhoneContact>> GetContactsAsync()
        {
            if (string.IsNullOrWhiteSpace(PhoneConfig.PhoneIp))
            {
                return new List<PhoneContact>();
            }

            try
            {
                string url = $"{GetBaseUrl()}/contacts";
                using var response = await _httpClient.GetAsync(url);

                if (response.StatusCode == HttpStatusCode.Forbidden)
                {
                    Console.WriteLine("[CONTACTS] HTTP 403 Forbidden: brak uprawnienia READ_CONTACTS na telefonie.");
                    return new List<PhoneContact>();
                }

                if (!response.IsSuccessStatusCode)
                {
                    Console.WriteLine($"[CONTACTS] HTTP {(int)response.StatusCode}");
                    return new List<PhoneContact>();
                }

                string jsonResponse = await response.Content.ReadAsStringAsync();
                return JsonSerializer.Deserialize<List<PhoneContact>>(jsonResponse, JsonOptions)
                       ?? new List<PhoneContact>();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Błąd podczas pobierania kontaktów: {ex.Message}");
                return new List<PhoneContact>();
            }
        }
    }
}
