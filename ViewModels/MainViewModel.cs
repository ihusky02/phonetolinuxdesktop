using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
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
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using phonetolinux.Services;
using phonetolinux.Models;
using PhoneToLinux.Security;
using phonetolinux.Plugins;

namespace phonetolinux.ViewModels
{
    public partial class MainViewModel : ObservableObject
    {
        private static readonly byte[] MasterKey = SHA256.HashData(Encoding.UTF8.GetBytes("PhoneToLinux_MasterKey2026_Salt"));
        private static readonly HttpClient SharedHttpClient = new() { Timeout = TimeSpan.FromSeconds(5) };

        private readonly SecureStorageService _storageService;
        private readonly ContactsPlugin _contactsPlugin;
        private readonly SmsPlugin _smsPlugin;
        private readonly ConversationsPlugin _conversationsPlugin;
        private readonly PhoneCallPlugin _phoneCallPlugin;
        private readonly PhoneSsePlugin _phoneSsePlugin;
        private readonly LinuxNotificationPlugin _notificationPlugin;
        private readonly DeviceInfoService _deviceInfoService;
        private readonly BluetoothAudioService _bluetoothAudioService;
        private readonly EmojiPlugin _emojiPlugin = new();
        private readonly string _storageDirectory;
        private PairingListenerService? _pairingListener;

        private sealed record PendingOutgoingSms(string NormalizedKey, string Text, int MinExpectedCount, DateTimeOffset SentAt);

        private string? _lastNotifiedIncomingCaller;
        private readonly List<PendingOutgoingSms> _pendingOutgoingMessages = new();
        private readonly object _pendingOutgoingLock = new();
        private bool _suppressConversationSelectionReload;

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

        // --- CONNECTED DEVICE TELEMETRY (Fairphone 5 & Android 17) ---

        [ObservableProperty]
        private string _connectedDeviceName = "Telefon Android";

        [ObservableProperty]
        private string _connectedDeviceSubtitle = "";

        [ObservableProperty]
        private string _connectedDeviceBatteryText = "";

        [ObservableProperty]
        private bool _isFairphone5;

        [ObservableProperty]
        private string _connectedDeviceIp = "";

        [ObservableProperty]
        private bool _isSseConnected = true;

        [ObservableProperty]
        private string _connectionStatusText = "Połączono";

        // --- GLOBAL & TAB ERROR / STATUS BANNERS ---

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasAppStatusBanner))]
        private string _appStatusBanner = "";

        public bool HasAppStatusBanner => !string.IsNullOrWhiteSpace(AppStatusBanner);

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasContactsStatusMessage))]
        private string _contactsStatusMessage = "";

        public bool HasContactsStatusMessage => !string.IsNullOrWhiteSpace(ContactsStatusMessage);

        [RelayCommand]
        private void DismissAppStatusBanner()
        {
            AppStatusBanner = string.Empty;
        }

        // --- ACTIVE CHAT & CALL STATE ---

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
            if (value != null && !_suppressConversationSelectionReload)
            {
                _ = SelectConversation(value);
            }
        }

        [ObservableProperty]
        private bool _isInCall = false;

        [ObservableProperty]
        private bool _isIncomingCall = false;

        [ObservableProperty]
        private string _activeCallContactName = "Nieznany kontakt";

        [ObservableProperty]
        private string _activeCallNumber = "";

        [ObservableProperty]
        private string _callStatusText = "";

        [ObservableProperty]
        private bool _isBluetoothAudioEnabled = false;

        [ObservableProperty]
        private bool _autoRouteBluetoothAudio = PhoneConfig.AutoRouteBluetoothAudio;

        partial void OnAutoRouteBluetoothAudioChanged(bool value)
        {
            PhoneConfig.SaveAutoRouteBluetoothAudio(value);
        }

        [ObservableProperty]
        private bool _isBluetoothAudioBusy = false;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasBluetoothAudioStatus))]
        private string _bluetoothAudioStatus = "";

        public bool HasBluetoothAudioStatus => !string.IsNullOrWhiteSpace(BluetoothAudioStatus);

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

        public string CurrentVersion => Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.1.0";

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
            _bluetoothAudioService = new BluetoothAudioService(SharedHttpClient);

            _storageDirectory = PhoneConfig.GetStorageDirectory();

            // Subscribe to SSE plugin events
            _phoneSsePlugin.OnCallReceived += HandleIncomingCall;
            _phoneSsePlugin.OnCallActive += HandleCallActive;
            _phoneSsePlugin.OnCallEnded += HandleCallEnded;
            _phoneSsePlugin.OnSmsReceived += HandleIncomingSms;
            _phoneSsePlugin.OnConnectionStateChanged += HandleSseConnectionStateChanged;

            LoadEmojisFromPlugin();
            _pairing = new PairingViewModel();
            CheckPairingStatus();
            StartRealtimeChatPolling();
            StartDeviceInfoPolling();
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
            }
        }

        [RelayCommand]
        private void InsertEmoji(string emoji)
        {
            CurrentMessageText = (CurrentMessageText ?? "") + emoji;
        }

        private void ApplyDeviceInfo(DeviceInfo? info)
        {
            if (info == null) return;

            Dispatcher.UIThread.Post(() =>
            {
                IsFairphone5 = info.IsFairphone5;
                ConnectedDeviceName = info.DisplayName;
                ConnectedDeviceSubtitle = info.Subtitle;
                ConnectedDeviceBatteryText = info.BatteryText;

                if (!string.IsNullOrWhiteSpace(info.PhoneIp))
                {
                    ConnectedDeviceIp = info.PhoneIp;
                }
            });
        }

        public async Task RefreshDeviceInfoAsync()
        {
            string targetIp = !string.IsNullOrWhiteSpace(ConnectedDeviceIp) ? ConnectedDeviceIp : PhoneConfig.PhoneIp;
            if (string.IsNullOrWhiteSpace(targetIp)) return;

            var (info, _) = await _deviceInfoService.GetDeviceInfoAsync(targetIp);
            if (info != null)
            {
                ApplyDeviceInfo(info);
            }
        }

        private void StartDeviceInfoPolling()
        {
            Task.Run(async () =>
            {
                while (true)
                {
                    await Task.Delay(TimeSpan.FromSeconds(60));
                    try
                    {
                        if (IsPaired)
                        {
                            await RefreshDeviceInfoAsync();
                        }
                    }
                    catch { }
                }
            });
        }

        public void CheckPairingStatus()
        {
            string pairedFilePath = Path.Combine(_storageDirectory, "paired_device.dat");
            IsPaired = File.Exists(pairedFilePath);

            if (IsPaired)
            {
                SelectedTabIndex = 2;
                ConnectedDeviceIp = PhoneConfig.PhoneIp ?? "";
                try
                {
                    string decryptedPayload = _storageService.ReadAndDecrypt(pairedFilePath);
                    var deviceInfo = DeviceInfoService.ParseDeviceInfoJson(decryptedPayload);
                    ApplyDeviceInfo(deviceInfo);

                    string savedIp = deviceInfo?.PhoneIp ?? "";
                    if (!string.IsNullOrWhiteSpace(savedIp))
                    {
                        ConnectedDeviceIp = savedIp;
                        if (!string.Equals(PhoneConfig.PhoneIp, savedIp, StringComparison.Ordinal))
                        {
                            PhoneConfig.SaveIp(savedIp);
                        }
                        if (!string.IsNullOrWhiteSpace(deviceInfo?.PairingSecret) &&
                            string.IsNullOrWhiteSpace(PhoneConfig.PairingSecret))
                        {
                            PhoneConfig.SaveSecret(deviceInfo.PairingSecret);
                        }

                        Console.WriteLine($"[SSE START] Starting listener on IP: {savedIp}");
                        _phoneSsePlugin.Initialize(savedIp, 5000);
                    }
                    else if (!string.IsNullOrWhiteSpace(PhoneConfig.PhoneIp))
                    {
                        _phoneSsePlugin.Initialize(PhoneConfig.PhoneIp, 5000);
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[SSE ERROR] Error during SSE plugin startup: {ex.Message}");
                }

                _ = RefreshDeviceInfoAsync();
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
                    UpdateStatusMessage = $"Dostępna wersja v{newVersion} — otwieranie pobierania...";
                    await UpdateService.DownloadAndInstallUpdateAsync(downloadUrl);
                    UpdateStatusMessage = $"Uruchomiono aktualizację do wersji v{newVersion}.";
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

        private void HandleSseConnectionStateChanged(bool connected, string? hint)
        {
            Dispatcher.UIThread.Post(() =>
            {
                IsSseConnected = connected;
                ConnectionStatusText = connected ? "Połączono" : "Wznawianie połączenia...";
                if (connected)
                {
                    if (!string.IsNullOrWhiteSpace(AppStatusBanner) &&
                        AppStatusBanner.Contains("strumieniem zdarzeń", StringComparison.OrdinalIgnoreCase))
                    {
                        AppStatusBanner = string.Empty;
                    }
                    _ = RefreshDeviceInfoAsync();
                }
                else if (!string.IsNullOrWhiteSpace(hint))
                {
                    AppStatusBanner = hint;
                }
            });
        }

        private void HandleIncomingCall(string number, string sender)
        {
            bool hasRealNumber = !string.IsNullOrWhiteSpace(number) &&
                                 !string.Equals(number.Trim(), "Unknown", StringComparison.OrdinalIgnoreCase);
            bool hasRealSender = !string.IsNullOrWhiteSpace(sender) &&
                                 !string.Equals(sender.Trim(), "Unknown", StringComparison.OrdinalIgnoreCase);

            string rawNumber = hasRealNumber ? number.Trim() : (hasRealSender ? sender.Trim() : "Unknown");
            string displayName = string.Equals(rawNumber, "Unknown", StringComparison.OrdinalIgnoreCase)
                ? "Nieznany numer"
                : ResolveContactName(rawNumber, hasRealSender ? sender.Trim() : null);

            Console.WriteLine($"[SSE CALL] incoming_call: '{rawNumber}', Resolved: '{displayName}'");

            Dispatcher.UIThread.Post(() =>
            {
                bool alreadyRinging = IsInCall && IsIncomingCall;

                // If overlay is already open with a real caller, do not downgrade back to "Unknown"
                if (alreadyRinging &&
                    string.Equals(rawNumber, "Unknown", StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrWhiteSpace(ActiveCallNumber) &&
                    !string.Equals(ActiveCallNumber, "Unknown", StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                // Update existing call overlay in-place instead of spawning a second popup
                ActiveCallNumber = string.Equals(rawNumber, "Unknown", StringComparison.OrdinalIgnoreCase) ? "" : rawNumber;
                ActiveCallContactName = displayName;
                CallStatusText = "Połączenie przychodzące...";
                IsIncomingCall = true;
                IsInCall = true;

                // Avoid duplicate desktop notification when same caller arrives twice
                string notifyKey = $"{displayName}|{rawNumber}";
                bool shouldNotify = !alreadyRinging ||
                                    (!string.Equals(rawNumber, "Unknown", StringComparison.OrdinalIgnoreCase) &&
                                     !string.Equals(_lastNotifiedIncomingCaller, notifyKey, StringComparison.OrdinalIgnoreCase));

                if (shouldNotify)
                {
                    _lastNotifiedIncomingCaller = notifyKey;
                    string notifBody = string.IsNullOrEmpty(ActiveCallNumber) || string.Equals(displayName, ActiveCallNumber, StringComparison.OrdinalIgnoreCase)
                        ? displayName
                        : $"{displayName} ({ActiveCallNumber})";

                    _notificationPlugin.ShowNotification(
                        title: "Połączenie przychodzące",
                        message: notifBody,
                        icon: "call-start",
                        urgency: "critical"
                    );
                }
            });
        }

        private void HandleCallActive(string number)
        {
            Console.WriteLine($"[SSE CALL] call_active: '{number}'");

            Dispatcher.UIThread.Post(() =>
            {
                bool hasCallerInfo = !string.IsNullOrWhiteSpace(number) &&
                                     !string.Equals(number.Trim(), "Unknown", StringComparison.OrdinalIgnoreCase);

                if (hasCallerInfo)
                {
                    string clean = number.Trim();
                    ActiveCallNumber = clean;
                    ActiveCallContactName = ResolveContactName(clean, null);
                }

                CallStatusText = "Trwające połączenie";
                IsIncomingCall = false;
                IsInCall = true;
            });

            if (AutoRouteBluetoothAudio)
            {
                _ = AutoEnableBluetoothAudioAsync(initialDelayMs: 300, retryDelayMs: 1500);
            }
        }

        private void HandleCallEnded()
        {
            Console.WriteLine("[SSE CALL] call_ended received.");

            bool wasBtEnabled = IsBluetoothAudioEnabled;

            Dispatcher.UIThread.Post(() =>
            {
                IsInCall = false;
                IsIncomingCall = false;
                CallStatusText = string.Empty;
                IsBluetoothAudioEnabled = false;
                BluetoothAudioStatus = string.Empty;
                _lastNotifiedIncomingCaller = null;
            });

            if (wasBtEnabled)
            {
                _ = _bluetoothAudioService.SetBluetoothAudioAsync(false);
            }
        }

        private void HandleIncomingSms(string sender, string message)
        {
            string displaySender = ResolveContactName(sender, null);

            _notificationPlugin.ShowNotification(
                title: $"Wiadomość SMS od: {displaySender}",
                message: message,
                icon: "mail-unread",
                urgency: "normal"
            );

            Dispatcher.UIThread.Post(() =>
            {
                if (IsSenderActiveChat(sender))
                {
                    // Refresh full active chat from /messages and immediately show incoming message if not yet present
                    if (MessagesList.Count == 0 ||
                        MessagesList[^1].IsOutgoing ||
                        !string.Equals(MessagesList[^1].Text, message, StringComparison.Ordinal))
                    {
                        MessagesList.Add(new ChatMessageItem { Text = message, IsOutgoing = false });
                    }
                    _ = PollActiveChatMessagesAsync();
                }

                _ = LoadConversationsAsync();
            });
        }

        private bool IsSenderActiveChat(string sender)
        {
            if (string.IsNullOrWhiteSpace(sender)) return false;

            string trimmedSender = sender.Trim();
            string cleanSenderDigits = GetLast9Digits(trimmedSender);
            bool senderHasDigits = !trimmedSender.Any(char.IsLetter) && cleanSenderDigits.Length >= 4;

            // 1. Direct exact or normalized phone number match with active PhoneNumber
            if (!string.IsNullOrWhiteSpace(PhoneNumber))
            {
                if (string.Equals(PhoneNumber.Trim(), trimmedSender, StringComparison.OrdinalIgnoreCase))
                    return true;

                if (senderHasDigits && GetLast9Digits(PhoneNumber) == cleanSenderDigits)
                    return true;
            }

            // 2. Match against SelectedConversation (number or contact name)
            if (SelectedConversation != null)
            {
                if (!string.IsNullOrWhiteSpace(SelectedConversation.PhoneNumber))
                {
                    if (string.Equals(SelectedConversation.PhoneNumber.Trim(), trimmedSender, StringComparison.OrdinalIgnoreCase))
                        return true;
                    if (senderHasDigits && GetLast9Digits(SelectedConversation.PhoneNumber) == cleanSenderDigits)
                        return true;
                }

                if (!string.IsNullOrWhiteSpace(SelectedConversation.ContactName) &&
                    string.Equals(SelectedConversation.ContactName.Trim(), trimmedSender, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            // 3. Direct match with active ContactName (when Android sends resolved contact name in "sender")
            if (!string.IsNullOrWhiteSpace(ContactName) &&
                string.Equals(ContactName.Trim(), trimmedSender, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            // 4. Cross-match via full contact list (handles multi-number contacts and name<->number mapping)
            string activePhoneDigits = GetLast9Digits(PhoneNumber);
            foreach (var contact in _allContacts)
            {
                bool contactMatchesActive =
                    (!string.IsNullOrWhiteSpace(ContactName) &&
                     string.Equals(contact.Name?.Trim(), ContactName.Trim(), StringComparison.OrdinalIgnoreCase)) ||
                    (!string.IsNullOrEmpty(activePhoneDigits) &&
                     contact.PhoneNumbers.Any(n => GetLast9Digits(n) == activePhoneDigits));

                if (!contactMatchesActive) continue;

                if (string.Equals(contact.Name?.Trim(), trimmedSender, StringComparison.OrdinalIgnoreCase))
                    return true;

                if (senderHasDigits && contact.PhoneNumbers.Any(n => GetLast9Digits(n) == cleanSenderDigits))
                    return true;
            }

            return false;
        }

        private void StartRealtimeChatPolling()
        {
            Task.Run(async () =>
            {
                int tick = 0;
                while (true)
                {
                    await Task.Delay(2500);
                    tick++;
                    try
                    {
                        if (IsPaired && SelectedTabIndex == 2)
                        {
                            if (!string.IsNullOrEmpty(PhoneNumber) && PhoneNumber != "Select contact")
                            {
                                await PollActiveChatMessagesAsync();
                            }

                            // Periodically refresh conversation list (~10s) so SMS sent from phone also appear
                            if (tick % 4 == 0)
                            {
                                await LoadConversationsAsync();
                            }
                        }
                    }
                    catch { }
                }
            });
        }

        private static string NormalizeAddressKey(string? address)
        {
            if (string.IsNullOrWhiteSpace(address)) return string.Empty;
            string trimmed = address.Trim();
            if (trimmed.Any(char.IsLetter))
                return trimmed.ToLowerInvariant();
            return GetLast9Digits(trimmed);
        }

        private void RecordPendingOutgoingSms(string targetNumber, string text)
        {
            string key = NormalizeAddressKey(targetNumber);
            if (string.IsNullOrEmpty(key)) return;

            int existingCount = MessagesList.Count(m => m.IsOutgoing && string.Equals(m.Text, text, StringComparison.Ordinal));
            lock (_pendingOutgoingLock)
            {
                _pendingOutgoingMessages.Add(new PendingOutgoingSms(
                    key,
                    text,
                    existingCount + 1,
                    DateTimeOffset.UtcNow));
            }
        }

        private List<ChatMessageItem> MergeWithPendingOutgoing(string address, List<ChatMessageItem> serverMessages)
        {
            string key = NormalizeAddressKey(address);
            var merged = new List<ChatMessageItem>(serverMessages);
            if (string.IsNullOrEmpty(key)) return merged;

            DateTimeOffset cutoff = DateTimeOffset.UtcNow.AddMinutes(-30);
            lock (_pendingOutgoingLock)
            {
                _pendingOutgoingMessages.RemoveAll(p => p.SentAt < cutoff);

                var confirmed = new List<PendingOutgoingSms>();
                foreach (var pending in _pendingOutgoingMessages.Where(p => p.NormalizedKey == key))
                {
                    int serverCount = serverMessages.Count(m =>
                        m.IsOutgoing && string.Equals(m.Text, pending.Text, StringComparison.Ordinal));

                    if (serverCount >= pending.MinExpectedCount)
                    {
                        confirmed.Add(pending);
                    }
                    else
                    {
                        int mergedCount = merged.Count(m =>
                            m.IsOutgoing && string.Equals(m.Text, pending.Text, StringComparison.Ordinal));
                        if (mergedCount < pending.MinExpectedCount)
                        {
                            merged.Add(new ChatMessageItem { Text = pending.Text, IsOutgoing = true });
                        }
                    }
                }

                foreach (var item in confirmed)
                {
                    _pendingOutgoingMessages.Remove(item);
                }
            }

            return merged;
        }

        private static bool AreMessageListsEqual(IList<ChatMessageItem> current, IList<ChatMessageItem> updated)
        {
            if (current.Count != updated.Count) return false;
            for (int i = 0; i < current.Count; i++)
            {
                if (current[i].IsOutgoing != updated[i].IsOutgoing ||
                    !string.Equals(current[i].Text, updated[i].Text, StringComparison.Ordinal))
                {
                    return false;
                }
            }
            return true;
        }

        private async Task PollActiveChatMessagesAsync()
        {
            string currentAddress = PhoneNumber;
            if (string.IsNullOrWhiteSpace(currentAddress)) return;

            var candidates = BuildAddressCandidates(currentAddress);
            List<ChatMessageItem>? bestFetched = null;

            foreach (var target in candidates)
            {
                try
                {
                    string url = $"{PhoneConfig.GetBaseUrl()}/messages?address={Uri.EscapeDataString(target)}";
                    using HttpResponseMessage response = await SharedHttpClient.GetAsync(url);
                    if (response.IsSuccessStatusCode)
                    {
                        string json = await response.Content.ReadAsStringAsync();
                        var fetchedMessages = ParseMessagesJson(json);

                        if (fetchedMessages != null)
                        {
                            bestFetched = fetchedMessages;
                            if (fetchedMessages.Count > 0)
                            {
                                break;
                            }
                        }
                    }
                }
                catch { }
            }

            if (bestFetched == null) return;

            var merged = MergeWithPendingOutgoing(currentAddress, bestFetched);

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                // Ensure the user has not switched to another conversation while fetching
                if (!string.Equals(NormalizeAddressKey(PhoneNumber), NormalizeAddressKey(currentAddress), StringComparison.Ordinal))
                    return;

                if (!AreMessageListsEqual(MessagesList, merged))
                {
                    MessagesList.Clear();
                    foreach (var msg in merged) MessagesList.Add(msg);
                }
            });
        }

        private static List<string> BuildAddressCandidates(string addressInput)
        {
            var candidates = new List<string> { addressInput.Trim() };
            if (addressInput.Any(char.IsLetter))
            {
                candidates.Add(addressInput.Trim().ToLowerInvariant());
                candidates.Add(addressInput.Trim().ToUpperInvariant());
            }
            else
            {
                string cleanNoSpaces = new string(addressInput.Where(c => !char.IsWhiteSpace(c) && c != '-' && c != '(' && c != ')').ToArray());
                if (!string.IsNullOrEmpty(cleanNoSpaces) && !candidates.Contains(cleanNoSpaces))
                    candidates.Add(cleanNoSpaces);

                string last9 = GetLast9Digits(addressInput);
                if (!string.IsNullOrEmpty(last9) && !candidates.Contains(last9))
                    candidates.Add(last9);

                if (last9.Length == 9)
                {
                    string withPlus48 = "+48" + last9;
                    if (!candidates.Contains(withPlus48)) candidates.Add(withPlus48);
                }
            }

            return candidates.Distinct().ToList();
        }

        private static List<ChatMessageItem>? ParseMessagesJson(string json)
        {
            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            using JsonDocument doc = JsonDocument.Parse(json);

            if (doc.RootElement.ValueKind == JsonValueKind.Array)
            {
                return JsonSerializer.Deserialize<List<ChatMessageItem>>(json, options);
            }

            if (doc.RootElement.ValueKind == JsonValueKind.Object)
            {
                if (doc.RootElement.TryGetProperty("messages", out var msgs) && msgs.ValueKind == JsonValueKind.Array)
                {
                    return JsonSerializer.Deserialize<List<ChatMessageItem>>(msgs.GetRawText(), options);
                }
                if (doc.RootElement.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array)
                {
                    return JsonSerializer.Deserialize<List<ChatMessageItem>>(data.GetRawText(), options);
                }
            }

            return null;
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
                else if (index == 4 && StorageViewModel.Files.Count == 0) _ = StorageViewModel.LoadFilesAsync(StorageViewModel.CurrentPath);
            }
        }

        public async Task LoadContactsAsync()
        {
            try
            {
                var result = await _contactsPlugin.GetContactsWithStatusAsync();

                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    if (result.PermissionDenied || !string.IsNullOrWhiteSpace(result.ErrorMessage))
                    {
                        ContactsStatusMessage = result.ErrorMessage ?? "Nie udało się pobrać kontaktów.";
                        if (result.PermissionDenied)
                        {
                            AppStatusBanner = ContactsStatusMessage;
                        }
                    }
                    else
                    {
                        ContactsStatusMessage = string.Empty;
                    }

                    if (result.Contacts.Count > 0)
                    {
                        _allContacts.Clear();
                        foreach (var contact in result.Contacts)
                        {
                            if (!string.IsNullOrEmpty(contact.Name) && !_allContacts.Any(x => x.Name == contact.Name))
                            {
                                _allContacts.Add(contact);
                            }
                        }
                        FilterContacts();
                    }
                });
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
                    (!string.IsNullOrEmpty(c.PhoneNumber) && c.PhoneNumber.ToLower().Contains(query)) ||
                    c.PhoneNumbers.Any(n => n.ToLower().Contains(query))).ToList();

            ContactsList.Clear();
            foreach (var c in filtered)
            {
                ContactsList.Add(c);
            }
        }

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
                if (_allContacts.Count == 0 && string.IsNullOrEmpty(ContactsStatusMessage))
                {
                    await LoadContactsAsync();
                }

                var (fetchedThreads, errorMsg) = await _conversationsPlugin.GetConversationsWithStatusAsync();

                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    if (!string.IsNullOrWhiteSpace(errorMsg) && fetchedThreads.Count == 0)
                    {
                        AppStatusBanner = errorMsg;
                        return;
                    }

                    if (fetchedThreads.Count > 0)
                    {
                        var prevSelected = SelectedConversation;
                        string prevSelectedKey = NormalizeAddressKey(prevSelected?.PhoneNumber ?? PhoneNumber);
                        var existingLocalThreads = _allConversations.ToList();

                        _allConversations.Clear();
                        ChatConversationItem? toSelect = null;
                        foreach (var thread in fetchedThreads)
                        {
                            string rawAddr = !string.IsNullOrWhiteSpace(thread.PhoneNumber) ? thread.PhoneNumber : thread.ContactName ?? "";
                            string displayName = ResolveContactName(rawAddr, thread.ContactName);
                            var item = new ChatConversationItem
                            {
                                ContactName = displayName,
                                LastMessage = thread.lastMessage ?? "...",
                                PhoneNumber = rawAddr
                            };

                            // Preserve newer pending outgoing message snippet if server has not saved it yet
                            string key = NormalizeAddressKey(rawAddr);
                            lock (_pendingOutgoingLock)
                            {
                                var latestPending = _pendingOutgoingMessages.LastOrDefault(p => p.NormalizedKey == key);
                                if (latestPending != null)
                                {
                                    item.LastMessage = latestPending.Text;
                                }
                            }

                            _allConversations.Add(item);

                            if (!string.IsNullOrEmpty(prevSelectedKey) &&
                                (NormalizeAddressKey(item.PhoneNumber) == prevSelectedKey ||
                                 (prevSelected != null && string.Equals(item.ContactName, prevSelected.ContactName, StringComparison.OrdinalIgnoreCase))))
                            {
                                toSelect = item;
                            }
                        }

                        // Keep any newly started local thread that still has pending outgoing messages
                        lock (_pendingOutgoingLock)
                        {
                            foreach (var pendingGroup in _pendingOutgoingMessages.GroupBy(p => p.NormalizedKey))
                            {
                                bool alreadyPresent = _allConversations.Any(c => NormalizeAddressKey(c.PhoneNumber) == pendingGroup.Key);
                                if (!alreadyPresent)
                                {
                                    var localPrev = existingLocalThreads.FirstOrDefault(c => NormalizeAddressKey(c.PhoneNumber) == pendingGroup.Key);
                                    var lastPending = pendingGroup.Last();
                                    var newConv = localPrev ?? new ChatConversationItem
                                    {
                                        ContactName = ResolveContactName(PhoneNumber, null),
                                        PhoneNumber = PhoneNumber,
                                        LastMessage = lastPending.Text
                                    };
                                    newConv.LastMessage = lastPending.Text;
                                    _allConversations.Insert(0, newConv);

                                    if (pendingGroup.Key == prevSelectedKey)
                                    {
                                        toSelect = newConv;
                                    }
                                }
                            }
                        }

                        FilterConversations();

                        if (toSelect != null && RecentConversations.Contains(toSelect))
                        {
                            _suppressConversationSelectionReload = true;
                            try
                            {
                                SelectedConversation = toSelect;
                            }
                            finally
                            {
                                _suppressConversationSelectionReload = false;
                            }
                        }
                    }
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[CONVERSATIONS ERROR] {ex.Message}");
            }
        }

        private string ResolveContactName(string rawPhoneNumber, string? serverContactName)
        {
            if (!string.IsNullOrWhiteSpace(serverContactName) &&
                serverContactName != rawPhoneNumber &&
                !serverContactName.StartsWith("+") &&
                !string.Equals(serverContactName, "Unknown", StringComparison.OrdinalIgnoreCase))
            {
                return serverContactName;
            }

            if (string.IsNullOrWhiteSpace(rawPhoneNumber)) return "Nieznany kontakt";
            if (rawPhoneNumber.Any(char.IsLetter)) return rawPhoneNumber;

            string cleanTarget = GetLast9Digits(rawPhoneNumber);
            if (string.IsNullOrEmpty(cleanTarget)) return rawPhoneNumber;

            foreach (var contact in _allContacts)
            {
                if (string.IsNullOrWhiteSpace(contact.Name)) continue;

                if (!string.IsNullOrWhiteSpace(contact.PhoneNumber) &&
                    GetLast9Digits(contact.PhoneNumber) == cleanTarget)
                {
                    return contact.Name;
                }

                if (contact.PhoneNumbers.Any(n => GetLast9Digits(n) == cleanTarget))
                {
                    return contact.Name;
                }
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

                string targetKey = NormalizeAddressKey(phoneNumber);
                var matchingConv = RecentConversations.FirstOrDefault(c =>
                    (!string.IsNullOrEmpty(c.PhoneNumber) && NormalizeAddressKey(c.PhoneNumber) == targetKey) ||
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
            if (string.IsNullOrWhiteSpace(phoneNumber)) return;

            string cleanNumber = phoneNumber.Trim();
            string resolvedName = ResolveContactName(cleanNumber, null);

            ActiveCallNumber = cleanNumber;
            ActiveCallContactName = resolvedName;
            CallStatusText = "Łączenie...";
            IsBluetoothAudioEnabled = false;
            BluetoothAudioStatus = string.Empty;
            IsInCall = true;
            IsIncomingCall = false;

            var result = await _phoneCallPlugin.StartCallWithStatusAsync(cleanNumber);
            if (!result.Success)
            {
                IsInCall = false;
                CallStatusText = string.Empty;
                AppStatusBanner = result.ErrorMessage ?? "Nie udało się wykonać połączenia.";
            }
            else if (AutoRouteBluetoothAudio)
            {
                _ = AutoEnableBluetoothAudioAsync(initialDelayMs: 1200, retryDelayMs: 2000);
            }
        }

        [RelayCommand]
        public async Task SendMessage()
        {
            if (string.IsNullOrWhiteSpace(CurrentMessageText)) return;
            string targetNumber = string.IsNullOrEmpty(PhoneNumber) && ActiveChat != null ? ActiveChat.PhoneNumber : PhoneNumber;
            if (string.IsNullOrEmpty(targetNumber)) return;

            string textToSend = _emojiPlugin.Execute(CurrentMessageText).Trim();
            if (string.IsNullOrWhiteSpace(textToSend)) return;

            var result = await _smsPlugin.SendSmsWithStatusAsync(targetNumber, textToSend);

            if (result.Success)
            {
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    RecordPendingOutgoingSms(targetNumber, textToSend);
                    MessagesList.Add(new ChatMessageItem { Text = textToSend, IsOutgoing = true });
                    CurrentMessageText = "";
                    AppStatusBanner = string.Empty;
                    UpsertLocalConversation(targetNumber, textToSend);
                });

                // Sync conversations with phone after giving Android Telephony time to store the sent SMS
                _ = Task.Run(async () =>
                {
                    await Task.Delay(2500);
                    await LoadConversationsAsync();
                });
            }
            else if (!string.IsNullOrWhiteSpace(result.ErrorMessage))
            {
                AppStatusBanner = result.ErrorMessage;
            }
        }

        private void UpsertLocalConversation(string targetNumber, string lastMessageText)
        {
            string targetKey = NormalizeAddressKey(targetNumber);
            var existing = _allConversations.FirstOrDefault(c =>
                NormalizeAddressKey(c.PhoneNumber) == targetKey ||
                (!string.IsNullOrWhiteSpace(ContactName) && string.Equals(c.ContactName, ContactName, StringComparison.OrdinalIgnoreCase)));

            if (existing != null)
            {
                existing.LastMessage = lastMessageText;
                _allConversations.Remove(existing);
                _allConversations.Insert(0, existing);
            }
            else
            {
                existing = new ChatConversationItem
                {
                    ContactName = string.IsNullOrWhiteSpace(ContactName) ? ResolveContactName(targetNumber, null) : ContactName,
                    PhoneNumber = targetNumber,
                    LastMessage = lastMessageText
                };
                _allConversations.Insert(0, existing);
            }

            FilterConversations();

            if (RecentConversations.Contains(existing))
            {
                _suppressConversationSelectionReload = true;
                try
                {
                    SelectedConversation = existing;
                }
                finally
                {
                    _suppressConversationSelectionReload = false;
                }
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

            var result = await _conversationsPlugin.DeleteConversationWithStatusAsync(targetAddress);
            if (result.Success)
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
                AppStatusBanner = string.Empty;
            }
            else
            {
                // Do NOT remove from UI when Android blocks deletion (HTTP 500 / ROLE_SMS)
                AppStatusBanner = result.ErrorMessage ?? "Nie udało się usunąć rozmowy SMS.";
            }
        }

        public IRelayCommand DeleteChatCommand => DeleteConversationCommand;

        private async Task LoadMessagesForNumberAsync(string addressInput)
        {
            if (string.IsNullOrWhiteSpace(addressInput)) return;

            var candidates = BuildAddressCandidates(addressInput);
            List<ChatMessageItem> fetched = new();

            foreach (var target in candidates)
            {
                try
                {
                    string url = $"{PhoneConfig.GetBaseUrl()}/messages?address={Uri.EscapeDataString(target)}";
                    using HttpResponseMessage response = await SharedHttpClient.GetAsync(url);

                    if (response.IsSuccessStatusCode)
                    {
                        string json = await response.Content.ReadAsStringAsync();
                        var fetchedMessages = ParseMessagesJson(json);

                        if (fetchedMessages != null && fetchedMessages.Count > 0)
                        {
                            fetched = fetchedMessages;
                            break;
                        }
                    }
                    else
                    {
                        Console.WriteLine($"[MESSAGES DEBUG] Server returned HTTP {(int)response.StatusCode}");
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[MESSAGES ERROR] Failed fetching messages: {ex.Message}");
                }
            }

            var merged = MergeWithPendingOutgoing(addressInput, fetched);
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                MessagesList.Clear();
                foreach (var msg in merged) MessagesList.Add(msg);
            });
        }

        [RelayCommand]
        public void OnPairingCompleted()
        {
            IsPaired = true;
            SelectedTabIndex = 2;
            AppStatusBanner = string.Empty;

            string pairedFilePath = Path.Combine(_storageDirectory, "paired_device.dat");
            if (File.Exists(pairedFilePath))
            {
                try
                {
                    string decryptedPayload = _storageService.ReadAndDecrypt(pairedFilePath);
                    var deviceInfo = DeviceInfoService.ParseDeviceInfoJson(decryptedPayload);
                    ApplyDeviceInfo(deviceInfo);

                    string? savedIp = deviceInfo?.PhoneIp;
                    if (!string.IsNullOrEmpty(savedIp))
                    {
                        ConnectedDeviceIp = savedIp;
                        PhoneConfig.SaveIp(savedIp);
                        _phoneSsePlugin.Initialize(savedIp, 5000);
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[PAIRING ERROR] Could not read paired device info: {ex.Message}");
                }
            }

            _ = RefreshDeviceInfoAsync();
            _ = LoadConversationsAsync();
        }

        [RelayCommand]
        public void UnpairDevice()
        {
            string pFile = Path.Combine(_storageDirectory, "paired_device.dat");
            if (File.Exists(pFile)) File.Delete(pFile);
            IsPaired = false;
            IsFairphone5 = false;
            ConnectedDeviceName = "Telefon Android";
            ConnectedDeviceSubtitle = string.Empty;
            ConnectedDeviceBatteryText = string.Empty;
            SelectedTabIndex = 3;
            _phoneSsePlugin.Shutdown();
            _pairingListener = new PairingListenerService(this);
            _pairingListener.StartListening(5000);
            Pairing.GeneratePairingPinCode();
        }

        [RelayCommand]
        public void AppendNumber(string number) => DialerPhoneNumber += number;

        [RelayCommand]
        public void Backspace()
        {
            if (!string.IsNullOrEmpty(DialerPhoneNumber))
                DialerPhoneNumber = DialerPhoneNumber.Substring(0, DialerPhoneNumber.Length - 1);
        }

        [RelayCommand]
        public async Task Call()
        {
            if (!string.IsNullOrWhiteSpace(DialerPhoneNumber))
            {
                await CallSpecificNumber(DialerPhoneNumber);
            }
        }

        [RelayCommand]
        public async Task EndCall()
        {
            bool wasIncoming = IsIncomingCall;
            bool wasBtEnabled = IsBluetoothAudioEnabled;

            IsInCall = false;
            IsIncomingCall = false;
            CallStatusText = string.Empty;
            IsBluetoothAudioEnabled = false;
            BluetoothAudioStatus = string.Empty;
            _lastNotifiedIncomingCaller = null;

            if (wasBtEnabled)
            {
                _ = _bluetoothAudioService.SetBluetoothAudioAsync(false);
            }

            var result = await _phoneCallPlugin.EndCallWithStatusAsync(isReject: wasIncoming);
            if (!result.Success && !string.IsNullOrWhiteSpace(result.ErrorMessage))
            {
                AppStatusBanner = result.ErrorMessage;
            }
        }

        [RelayCommand]
        public async Task AnswerCall()
        {
            var result = await _phoneCallPlugin.AnswerCallWithStatusAsync();
            if (result.Success)
            {
                IsIncomingCall = false;
                CallStatusText = "Trwające połączenie";

                if (AutoRouteBluetoothAudio)
                {
                    _ = AutoEnableBluetoothAudioAsync(initialDelayMs: 600, retryDelayMs: 1800);
                }
            }
            else if (!string.IsNullOrWhiteSpace(result.ErrorMessage))
            {
                AppStatusBanner = result.ErrorMessage;
            }
        }

        private async Task AutoEnableBluetoothAudioAsync(int initialDelayMs, int retryDelayMs)
        {
            try
            {
                if (initialDelayMs > 0)
                {
                    await Task.Delay(initialDelayMs);
                }

                if (!IsInCall || IsBluetoothAudioEnabled || !AutoRouteBluetoothAudio)
                    return;

                var firstResult = await _bluetoothAudioService.SetBluetoothAudioAsync(true);
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    if (!IsInCall) return;
                    IsBluetoothAudioEnabled = firstResult.Success;
                    BluetoothAudioStatus = firstResult.Message;
                });

                if (firstResult.Success || firstResult.StatusCode == 403)
                    return;

                // Retry once after Android Telecom finishes switching audio mode to MODE_IN_CALL
                if (retryDelayMs > 0)
                {
                    await Task.Delay(retryDelayMs);
                    if (!IsInCall || IsBluetoothAudioEnabled || !AutoRouteBluetoothAudio)
                        return;

                    var retryResult = await _bluetoothAudioService.SetBluetoothAudioAsync(true);
                    await Dispatcher.UIThread.InvokeAsync(() =>
                    {
                        if (!IsInCall) return;
                        IsBluetoothAudioEnabled = retryResult.Success;
                        BluetoothAudioStatus = retryResult.Message;
                    });
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[BluetoothAudio Auto] {ex.Message}");
            }
        }

        [RelayCommand]
        public async Task ToggleBluetoothAudio()
        {
            if (IsBluetoothAudioBusy) return;

            bool targetState = !IsBluetoothAudioEnabled;
            IsBluetoothAudioBusy = true;
            BluetoothAudioStatus = targetState
                ? "Przełączanie audio na Bluetooth..."
                : "Wyłączanie audio Bluetooth...";

            try
            {
                var result = await _bluetoothAudioService.SetBluetoothAudioAsync(targetState);
                if (result.Success)
                {
                    IsBluetoothAudioEnabled = targetState;
                    BluetoothAudioStatus = result.Message;
                }
                else
                {
                    // Revert toggle on 403/404/500/timeout and show clear hint
                    IsBluetoothAudioEnabled = false;
                    BluetoothAudioStatus = result.Message;
                }
            }
            finally
            {
                IsBluetoothAudioBusy = false;
            }
        }
    }
}
