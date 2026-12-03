using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;

namespace phonetolinux.Services
{
    public class IncomingSmsMessage
    {
        public string sender { get; set; } = string.Empty;
        public string text { get; set; } = string.Empty;
    }

    public class PhonetoLinuxSMS
    {
        private readonly HttpClient _httpClient;
        private readonly SmsPlugin _smsPlugin;

        public PhonetoLinuxSMS()
        {
            _httpClient = new HttpClient
            {
                Timeout = TimeSpan.FromSeconds(5)
            };
            _smsPlugin = new SmsPlugin(_httpClient);
        }

        private string GetBaseUrl() => PhoneConfig.GetBaseUrl();

        public Task<bool> SendSmsAsync(string phoneNumber, string messageText) =>
            _smsPlugin.SendSmsAsync(phoneNumber, messageText);

        public async Task<List<IncomingSmsMessage>> GetIncomingSmsAsync()
        {
            if (string.IsNullOrWhiteSpace(PhoneConfig.PhoneIp))
            {
                return new List<IncomingSmsMessage>();
            }

            try
            {
                string url = $"{GetBaseUrl()}/incoming-sms";
                using HttpResponseMessage response = await _httpClient.GetAsync(url);

                if (response.IsSuccessStatusCode)
                {
                    string jsonResponse = await response.Content.ReadAsStringAsync();
                    var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
                    return JsonSerializer.Deserialize<List<IncomingSmsMessage>>(jsonResponse, options) ?? new List<IncomingSmsMessage>();
                }
            }
            catch
            {
                // Ignore transient network errors when idle
            }

            return new List<IncomingSmsMessage>();
        }
    }
}
