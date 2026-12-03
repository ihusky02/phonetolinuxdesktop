using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using phonetolinux.Models;
using PhoneToLinux.Core;

namespace phonetolinux.Services
{
    public record ContactsFetchResult(
        List<ContactItem> Contacts,
        bool PermissionDenied,
        string? ErrorMessage);

    /// <summary>
    /// Plugin responsible for fetching the list of contacts from the mobile device
    /// via an HTTP GET request, handling HTTP 403 (missing READ_CONTACTS) gracefully,
    /// and aggregating multiple numbers per contact.
    /// </summary>
    public class ContactsPlugin : IPhonePlugin
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        private readonly HttpClient _httpClient;

        public ContactsPlugin(HttpClient? httpClient = null)
        {
            _httpClient = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        }

        public string Endpoint => "/contacts";

        public string Execute(string queryParams)
        {
            return "{\"status\":\"ContactsPlugin active\"}";
        }

        public async Task<ContactsFetchResult> GetContactsWithStatusAsync()
        {
            if (string.IsNullOrWhiteSpace(PhoneConfig.PhoneIp))
            {
                return new ContactsFetchResult(new List<ContactItem>(), false, null);
            }

            try
            {
                string url = $"{PhoneConfig.GetBaseUrl()}/contacts";
                using var response = await _httpClient.GetAsync(url);
                string body = await response.Content.ReadAsStringAsync();

                if (response.StatusCode == HttpStatusCode.Forbidden)
                {
                    Console.WriteLine("[CONTACTS] HTTP 403 Forbidden - missing READ_CONTACTS permission on phone.");
                    return new ContactsFetchResult(
                        new List<ContactItem>(),
                        true,
                        "Brak uprawnienia dostępu do kontaktów (READ_CONTACTS) na telefonie. Przyznaj aplikacji PhoneToLinux dostęp do kontaktów w ustawieniach Androida.");
                }

                if (!response.IsSuccessStatusCode)
                {
                    string? serverErr = NetworkErrorHelper.TryExtractJsonError(body);
                    string msg = serverErr ?? $"Serwer telefonu zwrócił błąd HTTP {(int)response.StatusCode}.";
                    Console.WriteLine($"[CONTACTS ERROR] {msg}");
                    return new ContactsFetchResult(new List<ContactItem>(), false, msg);
                }

                var rawContacts = JsonSerializer.Deserialize<List<ContactItem>>(body, JsonOptions)
                                  ?? new List<ContactItem>();

                var groupedContacts = rawContacts
                    .Where(c => !string.IsNullOrWhiteSpace(c.Name))
                    .GroupBy(c => c.Name.Trim().ToLowerInvariant());

                var result = new List<ContactItem>();
                foreach (var g in groupedContacts)
                {
                    var contactName = g.First().Name.Trim();
                    var numbers = g
                        .Select(c => c.PhoneNumber?.Trim() ?? string.Empty)
                        .Where(n => !string.IsNullOrWhiteSpace(n))
                        .Distinct()
                        .ToList();

                    if (numbers.Count == 0) continue;

                    result.Add(new ContactItem
                    {
                        Name = contactName,
                        PhoneNumber = numbers[0],
                        PhoneNumbers = new ObservableCollection<string>(numbers),
                        SelectedPhoneNumber = numbers[0]
                    });
                }

                return new ContactsFetchResult(result.OrderBy(c => c.Name).ToList(), false, null);
            }
            catch (Exception ex)
            {
                string msg = NetworkErrorHelper.FormatConnectionError("Nie udało się pobrać kontaktów", ex);
                Console.WriteLine($"[CONTACTS ERROR] {msg}");
                return new ContactsFetchResult(new List<ContactItem>(), false, msg);
            }
        }

        public async Task<List<ContactItem>> GetContactsAsync()
        {
            var result = await GetContactsWithStatusAsync();
            return result.Contacts;
        }
    }
}
