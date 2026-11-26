using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using phonetolinux.Services;
using phonetolinux.Models;
using PhoneToLinux.Security;
using phonetolinux.Plugins; 
using phonetolinux.ViewModels;

namespace phonetolinux.ViewModels
{
    public partial class MainViewModel : ObservableObject
    {
        private static readonly byte[] MasterKey = SHA256.HashData(Encoding.UTF8.GetBytes("PhoneToLinux_MasterKey2026_Salt"));
        private static readonly HttpClient SharedHttpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };

        private readonly SecureStorageService _storageService;
        private readonly ContactsPlugin _contactsPlugin;
        private readonly SmsPlugin _smsPlugin;
        private readonly ConversationsPlugin _conversationsPlugin;
        private readonly PhoneCallPlugin _phoneCallPlugin;
        private readonly PhoneSsePlugin _phoneSsePlugin; 
        private readonly LinuxNotificationPlugin _notificationPlugin;
        private readonly EmojiPlugin _emojiPlugin = new();
        private readonly DeviceInfoService _deviceInfoService;
        private readonly string _storageDirectory;
        private PairingListenerService? _pairingListener;
        private DeviceInfoDto? _detectedDeviceInfo;
        private bool _isInitializingDevicePreferences;

        [ObservableProperty]
        private bool _isPaired;
        
        [ObservableProperty]
        private StorageBrowserViewModel _storageViewModel = new();

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsCallsTab))]
        [NotifyPropertyChangedFor(nameof(IsContactsTab))]
        [NotifyPropertyChangedFor(nameof(IsMessagesTab))]
        [NotifyPropertyChangedFor(nameof(IsSettingsTab))]
        [NotifyPropertyChangedFor(nameof(IsFilesTab))]
        private int _selectedTabIndex;

        public bool IsCallsTab => SelectedTabIndex == 0;
        public bool IsContactsTab => SelectedTabIndex == 1;
        public bool IsMessagesTab => SelectedTabIndex == 2;
        public bool IsSettingsTab => SelectedTabIndex == 3;
        public bool IsFilesTab => SelectedTabIndex == 4;

        [ObservableProperty]
        private PairingViewModel _pairing;

        [ObservableProperty]
        private DialerViewModel _dialer = new();

        [ObservableProperty]
        private ChatViewModel _activeChat = new();

        [ObservableProperty]
        private string _currentTheme = "Light";

        [ObservableProperty]
        private bool _isDarkMode = false;

        partial void OnIsDarkModeChanged(bool value)
        {
            CurrentTheme = value ? "Dark" : "Light";
            if (Application.Current != null)
            {
                Application.Current.RequestedThemeVariant = value ? ThemeVariant.Dark : ThemeVariant.Light;
            }
        }

        [ObservableProperty]
        private string _connectedDeviceName = "Telefon Android";

        [ObservableProperty]
        private string _connectedDeviceIp = "";

        [ObservableProperty]
        private string _connectedDeviceSubtitle = "";

        [ObservableProperty]
        private IImage? _connectedDeviceImage;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasBatteryInfo))]
        [NotifyPropertyChangedFor(nameof(BatteryText))]
        private int? _deviceBatteryLevel;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(BatteryText))]
        private bool _isDeviceCharging;

        public bool HasBatteryInfo => DeviceBatteryLevel.HasValue;

        public string BatteryText => DeviceBatteryLevel.HasValue
            ? (IsDeviceCharging ? $"{DeviceBatteryLevel}% ⚡" : $"{DeviceBatteryLevel}%")
            : string.Empty;

        public ObservableCollection<DeviceFamilyOption> DeviceFamilyOptions { get; } = new();

        [ObservableProperty]
        private DeviceFamilyOption? _selectedDeviceFamily;

        partial void OnSelectedDeviceFamilyChanged(DeviceFamilyOption? value)
        {
            if (_isInitializingDevicePreferences || value == null) return;
            PhoneConfig.SaveDevicePreferences(value.Id, CustomDeviceName);
            ApplyDeviceProfile();
        }

        [ObservableProperty]
        private string _customDeviceName = "";

        partial void OnCustomDeviceNameChanged(string value)
        {
            if (_isInitializingDevicePreferences) return;
            PhoneConfig.SaveDevicePreferences(SelectedDeviceFamily?.Id ?? "auto", value ?? "");
            ApplyDeviceProfile();
        }

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasSelectedConversation))]
        private ChatConversationItem? _selectedConversation;

        public bool HasSelectedConversation => SelectedConversation != null || !string.IsNullOrWhiteSpace(PhoneNumber);

        [ObservableProperty]
        private ObservableCollection<EmojiItemModel> _availableEmojis = new();

        private static FluentIcons.Common.Symbol GetFluentSymbol(string name)
        {
            return name.ToLowerInvariant() switch
            {
                "smile" => FluentIcons.Common.Symbol.Emoji,
                "blush" => FluentIcons.Common.Symbol.Emoji,
                "laugh" => FluentIcons.Common.Symbol.EmojiLaugh,
                "heart" => FluentIcons.Common.Symbol.Heart,
                "thumbsup" => FluentIcons.Common.Symbol.ThumbLike,
                "fire" => FluentIcons.Common.Symbol.Fire,
                "rocket" => FluentIcons.Common.Symbol.Rocket,
                "dog" => FluentIcons.Common.Symbol.AnimalDog,
                "sparkles" => FluentIcons.Common.Symbol.Sparkle,
                "shiba_happy" => FluentIcons.Common.Symbol.AnimalDog,
                "shiba_love" => FluentIcons.Common.Symbol.Heart,
                "shiba_cool" => FluentIcons.Common.Symbol.Emoji,
                "shiba_sleep" => FluentIcons.Common.Symbol.EmojiMeh,
                "shiba_wow" => FluentIcons.Common.Symbol.EmojiSurprise,
                "shiba_paws" => FluentIcons.Common.Symbol.Sparkle,
                _ => FluentIcons.Common.Symbol.Emoji
            };
        }

        partial void OnSelectedConversationChanged(ChatConversationItem? value)
        {
            if (value != null)
            {
                _ = SelectConversation(value);
            }
        }

        [ObservableProperty]
        private bool _isInCall = false;

        [ObservableProperty]
        private bool _isIncomingCall = false;

        [ObservableProperty]
        private string _contactName = "Nieznany kontakt";

        [ObservableProperty]
        private string _dialerPhoneNumber = "";

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasSelectedConversation))]
        private string _phoneNumber = "";

        [ObservableProperty]
        private string _currentMessageText = "";

        [ObservableProperty]
        private string _conversationSearchQuery = "";

        partial void OnConversationSearchQueryChanged(string value)
        {
            FilterConversations();
        }

        private List<ChatConversationItem> _allConversations = new();

        // --- UPDATE SYSTEM PROPERTIES ---

        [ObservableProperty]
        private string _updateStatusMessage = "";

        [ObservableProperty]
        private bool _isCheckingForUpdates;

        /// <summary>
        /// Reads the current application version directly from the executing assembly.
        /// </summary>
        public string CurrentVersion => Assembly.GetExecutingAssembly().GetName().Version?.ToString(4) ?? "1.0.0.0";

        // ---------------------------------

        [ObservableProperty]
        private string _searchQuery = "";

        partial void OnSearchQueryChanged(string value)
        {
            FilterContacts();
        }

        [ObservableProperty]
        private bool _isSearchActive = false;

        private List<ContactItem> _allContacts = new();

        [ObservableProperty]
        private ObservableCollection<ContactItem> _contactsList = new();

        [ObservableProperty]
        private ObservableCollection<ChatConversationItem> _recentConversations = new();

        [ObservableProperty]
        private ObservableCollection<ChatMessageItem> _messagesList = new();

        public MainViewModel()
        {
            _storageService = new SecureStorageService(MasterKey);
            _contactsPlugin = new ContactsPlugin(SharedHttpClient);
            _smsPlugin = new SmsPlugin(SharedHttpClient);
            _conversationsPlugin = new ConversationsPlugin(SharedHttpClient);
            _phoneCallPlugin = new PhoneCallPlugin(SharedHttpClient);
            _phoneSsePlugin = new PhoneSsePlugin(); 
            _notificationPlugin = new LinuxNotificationPlugin();
            _deviceInfoService = new DeviceInfoService(SharedHttpClient);
            InitializeDeviceFamilyPreferences();
            
            _storageDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "phonetolinux");
            if (!Directory.Exists(_storageDirectory)) Directory.CreateDirectory(_storageDirectory);

            // Subscribe to SSE plugin events
            _phoneSsePlugin.OnCallReceived += HandleIncomingCall;
            _phoneSsePlugin.OnCallEnded += HandleCallEnded;
            _phoneSsePlugin.OnSmsReceived += HandleIncomingSms;

            LoadEmojisFromPlugin();
            _pairing = new PairingViewModel();
            CheckPairingStatus();
            StartRealtimeChatPolling();
        }

        private void LoadEmojisFromPlugin()
        {
            try
            {
                var jsonAssets = _emojiPlugin.Execute("assets");
                var assets = JsonSerializer.Deserialize<List<EmojiPlugin.EmojiAssetItem>>(jsonAssets);
                if (assets != null)
                {
                    foreach (var a in assets)
                    {
                        AvailableEmojis.Add(new EmojiItemModel
                        {
                            Name = a.Name,
                            Symbol = a.Unicode,
                            Shortcode = a.Shortcode,
                            AssetPath = a.AssetPath,
                            FluentSymbol = GetFluentSymbol(a.Name)
                        });
                    }
                }
            }
            catch
            {
                AvailableEmojis.Add(new EmojiItemModel { Name = "smile", Symbol = "😄", Shortcode = ":smile:", AssetPath = "avares://phonetolinux/Assets/Emojis/smile.png", FluentSymbol = FluentIcons.Common.Symbol.Emoji });
                AvailableEmojis.Add(new EmojiItemModel { Name = "blush", Symbol = "😊", Shortcode = ":blush:", AssetPath = "avares://phonetolinux/Assets/Emojis/blush.png", FluentSymbol = FluentIcons.Common.Symbol.Emoji });
                AvailableEmojis.Add(new EmojiItemModel { Name = "laugh", Symbol = "😂", Shortcode = ":laugh:", AssetPath = "avares://phonetolinux/Assets/Emojis/laugh.png", FluentSymbol = FluentIcons.Common.Symbol.EmojiLaugh });
                AvailableEmojis.Add(new EmojiItemModel { Name = "heart", Symbol = "❤️", Shortcode = ":heart:", AssetPath = "avares://phonetolinux/Assets/Emojis/heart.png", FluentSymbol = FluentIcons.Common.Symbol.Heart });
                AvailableEmojis.Add(new EmojiItemModel { Name = "thumbsup", Symbol = "👍", Shortcode = ":thumbsup:", AssetPath = "avares://phonetolinux/Assets/Emojis/thumbsup.png", FluentSymbol = FluentIcons.Common.Symbol.ThumbLike });
                AvailableEmojis.Add(new EmojiItemModel { Name = "fire", Symbol = "🔥", Shortcode = ":fire:", AssetPath = "avares://phonetolinux/Assets/Emojis/fire.png", FluentSymbol = FluentIcons.Common.Symbol.Fire });
                AvailableEmojis.Add(new EmojiItemModel { Name = "rocket", Symbol = "🚀", Shortcode = ":rocket:", AssetPath = "avares://phonetolinux/Assets/Emojis/rocket.png", FluentSymbol = FluentIcons.Common.Symbol.Rocket });
                AvailableEmojis.Add(new EmojiItemModel { Name = "dog", Symbol = "🐶", Shortcode = ":dog:", AssetPath = "avares://phonetolinux/Assets/Emojis/dog.png", FluentSymbol = FluentIcons.Common.Symbol.AnimalDog });
                AvailableEmojis.Add(new EmojiItemModel { Name = "sparkles", Symbol = "✨", Shortcode = ":sparkles:", AssetPath = "avares://phonetolinux/Assets/Emojis/sparkles.png", FluentSymbol = FluentIcons.Common.Symbol.Sparkle });
                AvailableEmojis.Add(new EmojiItemModel { Name = "shiba_happy", Symbol = "🐕😊", Shortcode = ":shiba_happy:", AssetPath = "avares://phonetolinux/Assets/Emojis/dog.png", FluentSymbol = FluentIcons.Common.Symbol.AnimalDog });
                AvailableEmojis.Add(new EmojiItemModel { Name = "shiba_love", Symbol = "🐶💖", Shortcode = ":shiba_love:", AssetPath = "avares://phonetolinux/Assets/Emojis/heart.png", FluentSymbol = FluentIcons.Common.Symbol.Heart });
                AvailableEmojis.Add(new EmojiItemModel { Name = "shiba_cool", Symbol = "😎🐕", Shortcode = ":shiba_cool:", AssetPath = "avares://phonetolinux/Assets/Emojis/dog.png", FluentSymbol = FluentIcons.Common.Symbol.Emoji });
                AvailableEmojis.Add(new EmojiItemModel { Name = "shiba_sleep", Symbol = "💤🐶", Shortcode = ":shiba_sleep:", AssetPath = "avares://phonetolinux/Assets/Emojis/dog.png", FluentSymbol = FluentIcons.Common.Symbol.EmojiMeh });
                AvailableEmojis.Add(new EmojiItemModel { Name = "shiba_wow", Symbol = "😲🐕", Shortcode = ":shiba_wow:", AssetPath = "avares://phonetolinux/Assets/Emojis/dog.png", FluentSymbol = FluentIcons.Common.Symbol.EmojiSurprise });
                AvailableEmojis.Add(new EmojiItemModel { Name = "shiba_paws", Symbol = "🐾🐾", Shortcode = ":shiba_paws:", AssetPath = "avares://phonetolinux/Assets/Emojis/sparkles.png", FluentSymbol = FluentIcons.Common.Symbol.Sparkle });
            }
        }

        [RelayCommand]
        private void InsertEmoji(string emoji)
        {
            CurrentMessageText = (CurrentMessageText ?? "") + emoji;
        }

        public void CheckPairingStatus()
        {
            string pairedFilePath = Path.Combine(_storageDirectory, "paired_device.dat");
            IsPaired = File.Exists(pairedFilePath);

            if (IsPaired)
            {
                // Open Messages tab by default to match Windows 11 Phone Link
                SelectedTabIndex = 2;
                ConnectedDeviceIp = PhoneConfig.PhoneIp ?? "";
                string? decryptedPayloadForDevice = null;
                try
                {
                    string decryptedPayload = _storageService.ReadAndDecrypt(pairedFilePath);
                    decryptedPayloadForDevice = decryptedPayload;
                    using var jsonDoc = JsonDocument.Parse(decryptedPayload);
                    if (jsonDoc.RootElement.TryGetProperty("phoneIp", out var ipProp))
                    {
                        string savedIp = ipProp.GetString() ?? "";
                        if (!string.IsNullOrEmpty(savedIp))
                        {
                            ConnectedDeviceIp = savedIp;
                            Console.WriteLine($"[SSE START] Starting listener on IP: {savedIp}");
                            
                            // Initialize the SSE plugin directly based on the IP loaded from the secure file
                            _phoneSsePlugin.Initialize(savedIp, 5000); 
                        }
                    }
                }
                catch (Exception ex)
                {
                    // Log the error instead of swallowing it silently
                    Console.WriteLine($"[SSE ERROR] Error during SSE plugin startup: {ex.Message}");
                }

                // Resolve device identity & artwork immediately from cache/pairing, then query /device/info
                _ = LoadDeviceProfileAsync(ConnectedDeviceIp, decryptedPayloadForDevice);

                // Preload conversations and contacts for immediate Phone Link experience
                _ = LoadConversationsAsync();
            }
            else
            {
                SelectedTabIndex = 3;
                _pairingListener = new PairingListenerService(this);
                _pairingListener.StartListening(5000);
            }
        }

        // --- UPDATE COMMAND & LOGIC ---

        [RelayCommand]
        public async Task CheckForUpdatesAsync()
        {
            if (IsCheckingForUpdates) return;

            try
            {
                IsCheckingForUpdates = true;
                UpdateStatusMessage = "Sprawdzanie aktualizacji...";

                var (hasUpdate, newVersion, changelog, downloadUrl) = await UpdateService.CheckForUpdatesAsync();

                if (hasUpdate && !string.IsNullOrEmpty(downloadUrl))
                {
                    UpdateStatusMessage = $"Pobieranie wersji v{newVersion}...";
                    
                    // Download .deb package and invoke installer via pkexec
                    await UpdateService.DownloadAndInstallUpdateAsync(downloadUrl);
                    
                    UpdateStatusMessage = "Uruchomiono instalator. Potwierdź uprawnienia, aby zaktualizować.";
                }
                else
                {
                    UpdateStatusMessage = "Korzystasz z najnowszej wersji.";
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[UPDATE ERROR] Failed to check or install updates: {ex.Message}");
                UpdateStatusMessage = "Nie udało się sprawdzić aktualizacji.";
            }
            finally
            {
                IsCheckingForUpdates = false;
            }
        }

        // --- SSE Event Handlers ---

        private void HandleIncomingCall(string number, string sender)
        {
            // Fallback: if number is empty/unknown, try to check sender argument
            string rawNumber = !string.IsNullOrEmpty(number) && number != "Unknown" ? number : sender;
            if (string.IsNullOrEmpty(rawNumber)) rawNumber = "Unknown";

            // Resolve contact name using the raw phone number
            string displayName = ResolveContactName(rawNumber, null);

            Console.WriteLine($"[TEST] Incoming call detected from: '{rawNumber}', Resolved Name: '{displayName}'");

            _notificationPlugin.ShowNotification(
                title: "Połączenie przychodzące",
                message: $"{displayName} ({rawNumber})",
                icon: "call-start",
                urgency: "critical"
            );

            // Dispatch to UI thread to update the view and force overlay open
            Dispatcher.UIThread.Post(() =>
            {
                PhoneNumber = rawNumber;
                ContactName = displayName;
                IsIncomingCall = true;
                IsInCall = true;
            });
        }

        private void HandleCallEnded()
        {
            Console.WriteLine("[TEST] Call ended event received.");
            
            Dispatcher.UIThread.Post(() =>
            {
                IsInCall = false;
                IsIncomingCall = false;
            });
        }

        private void HandleIncomingSms(string sender, string message)
        {
            _notificationPlugin.ShowNotification(
                title: $"Wiadomość SMS od: {sender}",
                message: message,
                icon: "mail-unread",
                urgency: "normal"
            );

            Dispatcher.UIThread.Post(() =>
            {
                if (IsSenderActiveChat(sender))
                {
                    MessagesList.Add(new ChatMessageItem { Text = message, IsOutgoing = false });
                }
                _ = LoadConversationsAsync();
            });
        }

        private bool IsSenderActiveChat(string sender)
        {
            if (string.IsNullOrWhiteSpace(sender)) return false;

            string cleanSender = GetLast9Digits(sender);
            string cleanPhone = GetLast9Digits(PhoneNumber);
            if (!string.IsNullOrEmpty(cleanPhone) && cleanPhone == cleanSender) return true;

            if (SelectedConversation != null)
            {
                string cleanConvPhone = GetLast9Digits(SelectedConversation.PhoneNumber);
                if (!string.IsNullOrEmpty(cleanConvPhone) && cleanConvPhone == cleanSender) return true;
                if (!string.IsNullOrEmpty(SelectedConversation.ContactName) && string.Equals(SelectedConversation.ContactName.Trim(), sender.Trim(), StringComparison.OrdinalIgnoreCase)) return true;
            }

            if (!string.IsNullOrEmpty(ContactName) && string.Equals(ContactName.Trim(), sender.Trim(), StringComparison.OrdinalIgnoreCase)) return true;

            foreach (var contact in ContactsList)
            {
                if (string.Equals(contact.Name?.Trim(), ContactName?.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    string cleanContactPhone = GetLast9Digits(contact.PhoneNumber);
                    if (!string.IsNullOrEmpty(cleanContactPhone) && cleanContactPhone == cleanSender) return true;
                }
            }

            return false;
        }

        private void StartRealtimeChatPolling()
        {
            Task.Run(async () =>
            {
                while (true)
                {
                    await Task.Delay(2000);
                    try
                    {
                        if (IsPaired && SelectedTabIndex == 2 && !string.IsNullOrEmpty(PhoneNumber) && PhoneNumber != "Select contact")
                        {
                            await PollActiveChatMessagesAsync();
                        }
                    }
                    catch { }
                }
            });
        }

        private async Task PollActiveChatMessagesAsync()
        {
            if (string.IsNullOrWhiteSpace(PhoneNumber)) return;

            List<string> candidates = new List<string> { PhoneNumber.Trim() };
            string last9 = GetLast9Digits(PhoneNumber);
            if (!string.IsNullOrEmpty(last9) && !candidates.Contains(last9)) candidates.Add(last9);
            string withPlus48 = "+48" + last9;
            if (!candidates.Contains(withPlus48)) candidates.Add(withPlus48);

            foreach (var target in candidates.Distinct())
            {
                try
                {
                    string url = $"{PhoneConfig.GetBaseUrl()}/messages?address={Uri.EscapeDataString(target)}";
                    HttpResponseMessage response = await SharedHttpClient.GetAsync(url);
                    if (response.IsSuccessStatusCode)
                    {
                        string json = await response.Content.ReadAsStringAsync();
                        List<ChatMessageItem>? fetchedMessages = null;
                        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };

                        using (JsonDocument doc = JsonDocument.Parse(json))
                        {
                            if (doc.RootElement.ValueKind == JsonValueKind.Array)
                            {
                                fetchedMessages = JsonSerializer.Deserialize<List<ChatMessageItem>>(json, options);
                            }
                            else if (doc.RootElement.ValueKind == JsonValueKind.Object)
                            {
                                if (doc.RootElement.TryGetProperty("messages", out var msgs) && msgs.ValueKind == JsonValueKind.Array)
                                {
                                    fetchedMessages = JsonSerializer.Deserialize<List<ChatMessageItem>>(msgs.GetRawText(), options);
                                }
                                else if (doc.RootElement.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array)
                                {
                                    fetchedMessages = JsonSerializer.Deserialize<List<ChatMessageItem>>(data.GetRawText(), options);
                                }
                            }
                        }

                        if (fetchedMessages != null)
                        {
                            await Dispatcher.UIThread.InvokeAsync(() =>
                            {
                                if (fetchedMessages.Count != MessagesList.Count)
                                {
                                    MessagesList.Clear();
                                    foreach (var msg in fetchedMessages) MessagesList.Add(msg);
                                }
                            });
                            return;
                        }
                    }
                }
                catch { }
            }
        }

        // --------------------------

        [RelayCommand]
        public void SelectTab(object? parameter)
        {
            if (parameter != null && int.TryParse(parameter.ToString(), out int index))
            {
                SelectedTabIndex = index;
                if (index == 1) _ = LoadContactsAsync();
                else if (index == 2) _ = LoadConversationsAsync();
            }
        }

        public async Task LoadContactsAsync()
        {
            try
            {
                var fetchedContacts = await _contactsPlugin.GetContactsAsync();
                if (fetchedContacts != null && fetchedContacts.Count > 0)
                {
                    _allContacts.Clear();
                    foreach (var contact in fetchedContacts)
                    {
                        if (!string.IsNullOrEmpty(contact.Name) && !_allContacts.Any(x => x.Name == contact.Name))
                        {
                            _allContacts.Add(contact);
                        }
                    }
                    FilterContacts();
                    return;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[CONTACTS ERROR] {ex.Message}");
            }
        }

        public void FilterContacts()
        {
            IsSearchActive = !string.IsNullOrEmpty(SearchQuery);
            var query = SearchQuery?.Trim().ToLower() ?? "";

            var filtered = string.IsNullOrEmpty(query)
                ? _allContacts
                : _allContacts.Where(c =>
                    (!string.IsNullOrEmpty(c.Name) && c.Name.ToLower().Contains(query)) ||
                    (!string.IsNullOrEmpty(c.PhoneNumber) && c.PhoneNumber.ToLower().Contains(query))).ToList();

            ContactsList.Clear();
            foreach (var c in filtered)
            {
                ContactsList.Add(c);
            }
        }

        /// <summary>
        /// Filters the recent conversations list based on the user's search query.
        /// </summary>
        public void FilterConversations()
        {
            var query = ConversationSearchQuery?.Trim().ToLower() ?? "";
            var filtered = string.IsNullOrEmpty(query)
                ? _allConversations
                : _allConversations.Where(c =>
                    (!string.IsNullOrEmpty(c.ContactName) && c.ContactName.ToLower().Contains(query)) ||
                    (!string.IsNullOrEmpty(c.PhoneNumber) && c.PhoneNumber.ToLower().Contains(query)) ||
                    (!string.IsNullOrEmpty(c.LastMessage) && c.LastMessage.ToLower().Contains(query))).ToList();

            RecentConversations.Clear();
            foreach (var item in filtered)
            {
                RecentConversations.Add(item);
            }
        }

        [RelayCommand]
        public async Task RefreshConversations()
        {
            await LoadConversationsAsync();
        }

        [RelayCommand]
        public async Task RefreshContacts()
        {
            await LoadContactsAsync();
        }

        [RelayCommand]
        public async Task CallCurrentChat()
        {
            if (!string.IsNullOrWhiteSpace(PhoneNumber))
            {
                await CallSpecificNumber(PhoneNumber);
            }
        }

        [RelayCommand]
        public void ClearDialer()
        {
            DialerPhoneNumber = "";
        }

        public async Task LoadConversationsAsync()
        {
            try
            {
                if (ContactsList.Count == 0) await LoadContactsAsync();

                var fetchedThreads = await _conversationsPlugin.GetConversationsFromServerAsync();
                if (fetchedThreads != null && fetchedThreads.Count > 0)
                {
                    var prevSelected = SelectedConversation;
                    _allConversations.Clear();
                    ChatConversationItem? toSelect = null;
                    foreach (var thread in fetchedThreads)
                    {
                        string rawAddr = !string.IsNullOrWhiteSpace(thread.PhoneNumber) ? thread.PhoneNumber : thread.ContactName ?? "";
                        string displayName = ResolveContactName(rawAddr, thread.ContactName);
                        var item = new ChatConversationItem { ContactName = displayName, LastMessage = thread.lastMessage ?? "...", PhoneNumber = rawAddr };
                        _allConversations.Add(item);

                        if (prevSelected != null && (item.PhoneNumber == prevSelected.PhoneNumber || item.ContactName == prevSelected.ContactName))
                        {
                            toSelect = item;
                        }
                    }

                    FilterConversations();

                    if (toSelect != null && RecentConversations.Contains(toSelect))
                    {
                        SelectedConversation = toSelect;
                    }
                    return;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[CONVERSATIONS ERROR] {ex.Message}");
            }
        }

        private string ResolveContactName(string rawPhoneNumber, string? serverContactName)
        {
            if (!string.IsNullOrWhiteSpace(serverContactName) && serverContactName != rawPhoneNumber && !serverContactName.StartsWith("+")) return serverContactName;
            if (string.IsNullOrWhiteSpace(rawPhoneNumber)) return "Nieznany kontakt";
            if (rawPhoneNumber.Any(char.IsLetter)) return rawPhoneNumber;

            string cleanTarget = GetLast9Digits(rawPhoneNumber);
            if (string.IsNullOrEmpty(cleanTarget)) return rawPhoneNumber;

            foreach (var contact in ContactsList)
            {
                if (string.IsNullOrWhiteSpace(contact.PhoneNumber)) continue;
                string cleanContactNum = GetLast9Digits(contact.PhoneNumber);
                if (cleanTarget == cleanContactNum && !string.IsNullOrWhiteSpace(contact.Name)) return contact.Name;
            }
            return rawPhoneNumber;
        }

        private static string GetLast9Digits(string number)
        {
            if (string.IsNullOrWhiteSpace(number)) return string.Empty;
            string digits = new string(number.Where(char.IsDigit).ToArray());
            return digits.Length > 9 ? digits.Substring(digits.Length - 9) : digits;
        }

        [RelayCommand]
        public void SendMessageToContact(string phoneNumber)
        {
            if (!string.IsNullOrEmpty(phoneNumber))
            {
                SelectedTabIndex = 2;
                PhoneNumber = phoneNumber;
                ContactName = ResolveContactName(phoneNumber, null);

                var matchingConv = RecentConversations.FirstOrDefault(c =>
                    (!string.IsNullOrEmpty(c.PhoneNumber) && c.PhoneNumber == phoneNumber) ||
                    (!string.IsNullOrEmpty(c.ContactName) && c.ContactName.Equals(ContactName, StringComparison.OrdinalIgnoreCase)));

                if (matchingConv != null)
                {
                    SelectedConversation = matchingConv;
                }
                else
                {
                    _ = LoadMessagesForNumberAsync(phoneNumber);
                }
            }
        }

        [RelayCommand]
        public async Task CallSpecificNumber(string phoneNumber)
        {
            if (!string.IsNullOrEmpty(phoneNumber))
            {
                PhoneNumber = phoneNumber;
                ContactName = ResolveContactName(phoneNumber, null);
                IsInCall = true;
                IsIncomingCall = false;
                await _phoneCallPlugin.StartCallAsync(phoneNumber);
            }
        }

        [RelayCommand]
        public async Task SendMessage()
        {
            if (string.IsNullOrWhiteSpace(CurrentMessageText)) return;
            string targetNumber = string.IsNullOrEmpty(PhoneNumber) && ActiveChat != null ? ActiveChat.PhoneNumber : PhoneNumber;
            if (string.IsNullOrEmpty(targetNumber)) return;

            // Process emoji shortcodes through Android Emoji Asset-Based Engine plugin
            string textToSend = _emojiPlugin.Execute(CurrentMessageText);
            bool success = await _smsPlugin.SendSmsAsync(targetNumber, textToSend);

            if (success)
            {
                MessagesList.Add(new ChatMessageItem { Text = textToSend, IsOutgoing = true });
                CurrentMessageText = "";
            }
        }

        [RelayCommand]
        public async Task SelectConversation(ChatConversationItem conversation)
        {
            if (conversation != null)
            {
                if (SelectedConversation != conversation)
                {
                    SelectedConversation = conversation;
                }

                string targetAddress = !string.IsNullOrWhiteSpace(conversation.PhoneNumber) ? conversation.PhoneNumber : conversation.ContactName;
                ContactName = string.IsNullOrWhiteSpace(conversation.ContactName) ? targetAddress : conversation.ContactName;
                PhoneNumber = targetAddress;

                if (ActiveChat != null) ActiveChat.PhoneNumber = PhoneNumber;
                
                await LoadMessagesForNumberAsync(targetAddress);
            }
        }

        [RelayCommand]
        public async Task DeleteConversation(ChatConversationItem? conversation)
        {
            if (conversation == null) return;
            string targetAddress = !string.IsNullOrWhiteSpace(conversation.PhoneNumber) ? conversation.PhoneNumber : conversation.ContactName;
            if (string.IsNullOrWhiteSpace(targetAddress)) return;

            bool success = await _conversationsPlugin.DeleteConversationAsync(targetAddress);
            if (success)
            {
                _allConversations.Remove(conversation);
                RecentConversations.Remove(conversation);
                if (PhoneNumber == targetAddress || ContactName == conversation.ContactName)
                {
                    MessagesList.Clear();
                    PhoneNumber = "";
                    ContactName = "";
                    SelectedConversation = null;
                }
            }
        }

        public IRelayCommand DeleteChatCommand => DeleteConversationCommand;

        /// <summary>
        /// Highly resilient JSON message parser with exhaustive error logging.
        /// </summary>
        private async Task LoadMessagesForNumberAsync(string addressInput)
        {
            if (string.IsNullOrWhiteSpace(addressInput)) return;

            List<string> candidates = new List<string> { addressInput.Trim() };
            if (addressInput.Any(char.IsLetter))
            {
                candidates.Add(addressInput.ToLowerInvariant());
                candidates.Add(addressInput.ToUpperInvariant());
            }
            else
            {
                string cleanNoSpaces = new string(addressInput.Where(c => !char.IsWhiteSpace(c) && c != '-' && c != '(' && c != ')').ToArray());
                if (!candidates.Contains(cleanNoSpaces)) candidates.Add(cleanNoSpaces);

                string last9 = GetLast9Digits(addressInput);
                if (!string.IsNullOrEmpty(last9) && !candidates.Contains(last9)) candidates.Add(last9);

                string withPlus48 = "+48" + last9;
                if (!candidates.Contains(withPlus48)) candidates.Add(withPlus48);
            }

            foreach (var target in candidates.Distinct())
            {
                try
                {
                    string url = $"{PhoneConfig.GetBaseUrl()}/messages?address={Uri.EscapeDataString(target)}";
                    Console.WriteLine($"\n[MESSAGES DEBUG] Requesting URL: {url}");
                    
                    HttpResponseMessage response = await SharedHttpClient.GetAsync(url);
                    
                    if (response.IsSuccessStatusCode)
                    {
                        string json = await response.Content.ReadAsStringAsync();
                        Console.WriteLine($"[MESSAGES DEBUG] RAW JSON RESPONSE from Android: {json}");

                        List<ChatMessageItem>? fetchedMessages = null;
                        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };

                        using (JsonDocument doc = JsonDocument.Parse(json))
                        {
                            if (doc.RootElement.ValueKind == JsonValueKind.Array)
                            {
                                fetchedMessages = JsonSerializer.Deserialize<List<ChatMessageItem>>(json, options);
                            }
                            else if (doc.RootElement.ValueKind == JsonValueKind.Object)
                            {
                                if (doc.RootElement.TryGetProperty("messages", out var msgs) && msgs.ValueKind == JsonValueKind.Array)
                                {
                                    fetchedMessages = JsonSerializer.Deserialize<List<ChatMessageItem>>(msgs.GetRawText(), options);
                                }
                                else if (doc.RootElement.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array)
                                {
                                    fetchedMessages = JsonSerializer.Deserialize<List<ChatMessageItem>>(data.GetRawText(), options);
                                }
                            }
                        }

                        if (fetchedMessages != null && fetchedMessages.Count > 0)
                        {
                            MessagesList.Clear();
                            foreach (var msg in fetchedMessages) MessagesList.Add(msg);
                            Console.WriteLine($"[MESSAGES DEBUG] SUCCESS - Displaying {fetchedMessages.Count} messages in UI.\n");
                            return;
                        }
                        else
                        {
                            Console.WriteLine("[MESSAGES DEBUG] JSON was parsed successfully, but the message array was empty []");
                        }
                    }
                    else
                    {
                        Console.WriteLine($"[MESSAGES DEBUG] Server returned HTTP {(int)response.StatusCode} {response.ReasonPhrase}");
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[MESSAGES ERROR] Critical failure parsing messages: {ex.Message}");
                }
            }
            
            MessagesList.Clear();
        }

        [RelayCommand]
        public void OnPairingCompleted()
        {
            IsPaired = true;
            SelectedTabIndex = 2;
            
            // Read the IP directly from the secured pairing file right after pairing
            string pairedFilePath = Path.Combine(_storageDirectory, "paired_device.dat");
            string? decryptedPayloadForDevice = null;
            if (File.Exists(pairedFilePath))
            {
                try
                {
                    string decryptedPayload = _storageService.ReadAndDecrypt(pairedFilePath);
                    decryptedPayloadForDevice = decryptedPayload;
                    using var jsonDoc = JsonDocument.Parse(decryptedPayload);
                    
                    if (jsonDoc.RootElement.TryGetProperty("phoneIp", out var ipProp))
                    {
                        string? savedIp = ipProp.GetString();
                        if (!string.IsNullOrEmpty(savedIp))
                        {
                            ConnectedDeviceIp = savedIp;
                            _phoneSsePlugin.Initialize(savedIp, 5000);
                        }
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[PAIRING ERROR] Could not read IP for SSE initialization: {ex.Message}");
                }
            }

            _ = LoadDeviceProfileAsync(ConnectedDeviceIp, decryptedPayloadForDevice);
            _ = LoadConversationsAsync();
        }

        private void InitializeDeviceFamilyPreferences()
        {
            _isInitializingDevicePreferences = true;
            try
            {
                DeviceFamilyOptions.Clear();
                foreach (var option in _deviceInfoService.GetFamilyOptions())
                {
                    DeviceFamilyOptions.Add(option);
                }

                CustomDeviceName = PhoneConfig.CustomDeviceName;
                string savedOverride = PhoneConfig.DeviceFamilyOverride;
                SelectedDeviceFamily = DeviceFamilyOptions.FirstOrDefault(
                    f => string.Equals(f.Id, savedOverride, StringComparison.OrdinalIgnoreCase))
                    ?? DeviceFamilyOptions.FirstOrDefault();

                // Restore last known device metadata before live network fetch completes
                if (!string.IsNullOrWhiteSpace(PhoneConfig.LastDeviceName) ||
                    !string.IsNullOrWhiteSpace(PhoneConfig.LastModel) ||
                    !string.IsNullOrWhiteSpace(PhoneConfig.LastManufacturer))
                {
                    _detectedDeviceInfo = new DeviceInfoDto
                    {
                        DeviceName = PhoneConfig.LastDeviceName,
                        Manufacturer = PhoneConfig.LastManufacturer,
                        Model = PhoneConfig.LastModel
                    };
                }

                ApplyDeviceProfile();
            }
            finally
            {
                _isInitializingDevicePreferences = false;
            }
        }

        /// <summary>
        /// Loads device identity from pairing payload and queries Android GET /device/info asynchronously.
        /// </summary>
        public async Task LoadDeviceProfileAsync(string phoneIp, string? decryptedPairingPayload = null)
        {
            if (!string.IsNullOrWhiteSpace(decryptedPairingPayload))
            {
                var pairedInfo = _deviceInfoService.ParseFromPairingPayload(decryptedPairingPayload);
                if (pairedInfo != null)
                {
                    _detectedDeviceInfo = pairedInfo;
                    Dispatcher.UIThread.Post(ApplyDeviceProfile);
                }
            }

            if (string.IsNullOrWhiteSpace(phoneIp)) return;

            var liveInfo = await _deviceInfoService.FetchFromPhoneAsync(phoneIp);
            if (liveInfo != null)
            {
                _detectedDeviceInfo = liveInfo;
                PhoneConfig.SaveDetectedDevice(liveInfo.DeviceName, liveInfo.Manufacturer, liveInfo.Model);
                Dispatcher.UIThread.Post(ApplyDeviceProfile);
            }
        }

        [RelayCommand]
        public async Task RefreshDeviceInfo()
        {
            await LoadDeviceProfileAsync(ConnectedDeviceIp);
        }

        private void ApplyDeviceProfile()
        {
            var profile = _deviceInfoService.ResolveProfile(
                _detectedDeviceInfo,
                SelectedDeviceFamily?.Id ?? PhoneConfig.DeviceFamilyOverride,
                CustomDeviceName);

            ConnectedDeviceName = profile.DisplayName;
            ConnectedDeviceSubtitle = profile.Subtitle;
            ConnectedDeviceImage = profile.DeviceImage;
            DeviceBatteryLevel = profile.BatteryLevel;
            IsDeviceCharging = profile.IsCharging;
        }

        [RelayCommand]
        public void UnpairDevice()
        {
            string pFile = Path.Combine(_storageDirectory, "paired_device.dat");
            if (File.Exists(pFile)) File.Delete(pFile);
            IsPaired = false;
            SelectedTabIndex = 3;
            _phoneSsePlugin.Shutdown(); // Stop listening when unpaired
            Pairing.GeneratePairingPinCode();
        }

        [RelayCommand]
        public void AppendNumber(string number) => DialerPhoneNumber += number;

        [RelayCommand]
        public void Backspace()
        {
            if (!string.IsNullOrEmpty(DialerPhoneNumber)) DialerPhoneNumber = DialerPhoneNumber.Substring(0, DialerPhoneNumber.Length - 1);
        }

        [RelayCommand]
        public async Task Call()
        {
            if (!string.IsNullOrEmpty(DialerPhoneNumber))
            {
                string numberToCall = DialerPhoneNumber;
                IsInCall = true;
                IsIncomingCall = false;
                PhoneNumber = numberToCall;
                ContactName = ResolveContactName(numberToCall, null);
                await _phoneCallPlugin.StartCallAsync(numberToCall);
            }
        }

        [RelayCommand]
        public async Task EndCall()
        {
            IsInCall = false;
            IsIncomingCall = false;
            
            // Depending on the state, we can either end an active call or reject an incoming one
            if (IsIncomingCall)
            {
                await _phoneSsePlugin.RejectCallAsync();
            }
            else
            {
                await _phoneCallPlugin.EndCallAsync();
            }
        }

        [RelayCommand]
        public async Task AnswerCall()
        {
            IsIncomingCall = false;
            // Use the SSE plugin to send the answer command to Android
            await _phoneSsePlugin.AnswerCallAsync(); 
        }
    }
}
