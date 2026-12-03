using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using PhoneToLinux.Core;

namespace phonetolinux.Services
{
    public record DeleteConversationResult(bool Success, int StatusCode, string? ErrorMessage);

    public class ConversationDto
    {
        [JsonPropertyName("contactName")]
        public string contactName { get; set; } = "";

        [JsonIgnore]
        public string ContactName
        {
            get => contactName;
            set => contactName = value;
        }

        [JsonPropertyName("phoneNumber")]
        public string phoneNumber { get; set; } = "";

        [JsonIgnore]
        public string PhoneNumber
        {
            get => phoneNumber;
            set => phoneNumber = value;
        }

        [JsonPropertyName("number")]
        public string Number
        {
            set => phoneNumber = string.IsNullOrWhiteSpace(phoneNumber) ? value : phoneNumber;
        }

        [JsonPropertyName("address")]
        public string Address
        {
            set => phoneNumber = string.IsNullOrWhiteSpace(phoneNumber) ? value : phoneNumber;
        }

        [JsonPropertyName("lastMessage")]
        public string lastMessage { get; set; } = "";

        [JsonPropertyName("date")]
        public long date { get; set; }

        [JsonPropertyName("isRead")]
        public bool isRead { get; set; } = true;
    }

    public class ConversationsPlugin : IPhonePlugin
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        private readonly HttpClient _httpClient;

        public ConversationsPlugin(HttpClient? httpClient = null)
        {
            _httpClient = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        }

        public string Endpoint => "/conversations";

        public string Execute(string queryParams)
        {
            return "{\"status\":\"ConversationsPlugin active\"}";
        }

        public async Task<(List<ConversationDto> Conversations, string? ErrorMessage)> GetConversationsWithStatusAsync()
        {
            if (string.IsNullOrWhiteSpace(PhoneConfig.PhoneIp))
            {
                return (new List<ConversationDto>(), null);
            }

            try
            {
                string url = $"{PhoneConfig.GetBaseUrl()}/conversations";
                using var response = await _httpClient.GetAsync(url);
                string body = await response.Content.ReadAsStringAsync();

                if (response.StatusCode == HttpStatusCode.Forbidden)
                {
                    return (new List<ConversationDto>(),
                        "Brak uprawnienia READ_SMS na telefonie. Przyznaj dostęp do wiadomości w ustawieniach Androida.");
                }

                if (!response.IsSuccessStatusCode)
                {
                    string? err = NetworkErrorHelper.TryExtractJsonError(body);
                    return (new List<ConversationDto>(), err ?? $"Błąd pobierania rozmów (HTTP {(int)response.StatusCode}).");
                }

                var conversations = JsonSerializer.Deserialize<List<ConversationDto>>(body, JsonOptions)
                                    ?? new List<ConversationDto>();

                foreach (var conv in conversations)
                {
                    if (string.IsNullOrWhiteSpace(conv.phoneNumber) && !string.IsNullOrWhiteSpace(conv.contactName))
                    {
                        conv.phoneNumber = conv.contactName;
                    }
                }

                var unique = conversations
                    .Where(c => !string.IsNullOrWhiteSpace(c.phoneNumber) || !string.IsNullOrWhiteSpace(c.contactName))
                    .DistinctBy(c => NormalizeSenderKey(c.phoneNumber))
                    .ToList();

                return (unique, null);
            }
            catch (Exception ex)
            {
                string msg = NetworkErrorHelper.FormatConnectionError("Nie udało się pobrać rozmów SMS", ex);
                Console.WriteLine($"[CONVERSATIONS ERROR] {msg}");
                return (new List<ConversationDto>(), msg);
            }
        }

        public async Task<List<ConversationDto>> GetConversationsFromServerAsync()
        {
            var (conversations, _) = await GetConversationsWithStatusAsync();
            return conversations;
        }

        /// <summary>
        /// Sends HTTP DELETE /delete_conversation?address=&lt;encoded&gt; and checks both HTTP status
        /// and JSON "success" field. Handles Android 11-17 default SMS app (ROLE_SMS) restriction (HTTP 500).
        /// </summary>
        public async Task<DeleteConversationResult> DeleteConversationWithStatusAsync(string address)
        {
            if (string.IsNullOrWhiteSpace(address) || string.IsNullOrWhiteSpace(PhoneConfig.PhoneIp))
            {
                return new DeleteConversationResult(false, 0, "Brak adresu rozmowy lub adresu IP telefonu.");
            }

            try
            {
                string encodedAddress = Uri.EscapeDataString(address.Trim());
                string url = $"{PhoneConfig.GetBaseUrl()}/delete_conversation?address={encodedAddress}";

                Console.WriteLine($"[DELETE DEBUG] Dispatching DELETE request to URL: {url}");

                using var request = new HttpRequestMessage(HttpMethod.Delete, url);
                using var response = await _httpClient.SendAsync(request);

                string responseBody = await response.Content.ReadAsStringAsync();
                int statusCode = (int)response.StatusCode;
                Console.WriteLine($"[DELETE DEBUG] Response status: {statusCode}, Body: {responseBody}");

                bool? jsonSuccess = null;
                string? jsonError = NetworkErrorHelper.TryExtractJsonError(responseBody);

                if (!string.IsNullOrWhiteSpace(responseBody))
                {
                    try
                    {
                        using var doc = JsonDocument.Parse(responseBody);
                        if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                            doc.RootElement.TryGetProperty("success", out var successProp) &&
                            (successProp.ValueKind == JsonValueKind.True || successProp.ValueKind == JsonValueKind.False))
                        {
                            jsonSuccess = successProp.GetBoolean();
                        }
                    }
                    catch
                    {
                        // Non-JSON response; rely on HTTP status code
                    }
                }

                if (response.IsSuccessStatusCode && jsonSuccess != false)
                {
                    return new DeleteConversationResult(true, statusCode, null);
                }

                if (statusCode == 500)
                {
                    string reason = !string.IsNullOrWhiteSpace(jsonError) ? $" ({jsonError})" : string.Empty;
                    return new DeleteConversationResult(
                        false,
                        statusCode,
                        $"Android zablokował usuwanie wiadomości SMS z aplikacji innej niż domyślna aplikacja Wiadomości{reason}.");
                }

                if (statusCode == 403)
                {
                    return new DeleteConversationResult(
                        false,
                        statusCode,
                        jsonError ?? "Brak uprawnień do usunięcia rozmowy SMS na telefonie.");
                }

                return new DeleteConversationResult(
                    false,
                    statusCode,
                    jsonError ?? $"Nie udało się usunąć rozmowy (HTTP {statusCode}).");
            }
            catch (Exception ex)
            {
                string msg = NetworkErrorHelper.FormatConnectionError("Nie udało się usunąć rozmowy", ex);
                Console.WriteLine($"[CONVERSATIONS ERROR] {msg}");
                return new DeleteConversationResult(false, 0, msg);
            }
        }

        public async Task<bool> DeleteConversationAsync(string address)
        {
            var result = await DeleteConversationWithStatusAsync(address);
            return result.Success;
        }

        private static string NormalizeSenderKey(string identifier)
        {
            if (string.IsNullOrWhiteSpace(identifier)) return string.Empty;

            if (identifier.Any(char.IsLetter))
            {
                return identifier.Trim().ToLowerInvariant();
            }

            var digits = new string(identifier.Where(char.IsDigit).ToArray());
            return digits.Length > 9 ? digits.Substring(digits.Length - 9) : digits;
        }
    }
}
