using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WebDav;
using phonetolinux.Models;
using phonetolinux.Services;

namespace phonetolinux.ViewModels;

public partial class StorageBrowserViewModel : ViewModelBase
{
    private static readonly HttpClient HeadHttpClient = new() { Timeout = TimeSpan.FromSeconds(5) };

    // Runtime storage for the active device IP address
    private static string _activeDeviceIp = string.Empty;

    [ObservableProperty]
    private string _currentPath = "/";

    [ObservableProperty]
    private ObservableCollection<PhoneFileItem> _files = new();

    [ObservableProperty]
    private PhoneFileItem? _selectedFile;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    [ObservableProperty]
    private bool _isErrorStatus;

    [ObservableProperty]
    private string _newFolderName = string.Empty;

    [ObservableProperty]
    private bool _isCreateFolderVisible;

    public StorageBrowserViewModel()
    {
        // Load root directory lazily once device IP is available
        if (!string.IsNullOrWhiteSpace(PhoneConfig.PhoneIp))
        {
            _ = LoadFilesAsync("/");
        }
    }

    private void SetStatus(string message, bool isError = false)
    {
        Dispatcher.UIThread.Post(() =>
        {
            StatusMessage = message;
            IsErrorStatus = isError;
        });
    }

    [RelayCommand]
    private void DismissStatus()
    {
        StatusMessage = string.Empty;
        IsErrorStatus = false;
    }

    [RelayCommand]
    private void ToggleCreateFolder()
    {
        IsCreateFolderVisible = !IsCreateFolderVisible;
        if (!IsCreateFolderVisible)
        {
            NewFolderName = string.Empty;
        }
    }

    /// <summary>
    /// Encodes each path segment cleanly with Uri.EscapeDataString while preserving '/'.
    /// </summary>
    private static string EncodeWebDavPath(string rawPath)
    {
        if (string.IsNullOrWhiteSpace(rawPath) || rawPath == "/")
            return "/";

        bool trailingSlash = rawPath.EndsWith('/');
        var segments = rawPath
            .Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Select(Uri.EscapeDataString);

        string encoded = "/" + string.Join("/", segments);
        if (trailingSlash && !encoded.EndsWith('/'))
        {
            encoded += "/";
        }
        return encoded;
    }

    private static string NormalizePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "/";
        string normalized = path.Trim();
        if (!normalized.StartsWith('/')) normalized = "/" + normalized;
        return normalized.Length > 1 ? normalized.TrimEnd('/') : normalized;
    }

    private async Task<string> GetDeviceIpAsync()
    {
        if (!string.IsNullOrEmpty(_activeDeviceIp) && await DeviceIpResolver.TestPortAsync(_activeDeviceIp, 5001, 400))
        {
            return _activeDeviceIp;
        }

        string autoIp = await DeviceIpResolver.ResolvePhoneIpAsync();
        if (!string.IsNullOrWhiteSpace(autoIp))
        {
            _activeDeviceIp = autoIp;
            return _activeDeviceIp;
        }

        var manualIp = await PromptForIpAddressAsync();
        if (!string.IsNullOrWhiteSpace(manualIp))
        {
            _activeDeviceIp = manualIp.Trim();
            PhoneConfig.SaveIp(_activeDeviceIp);
        }

        return _activeDeviceIp;
    }

    private async Task<string?> PromptForIpAddressAsync()
    {
        var desktop = Avalonia.Application.Current?.ApplicationLifetime as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime;
        if (desktop?.MainWindow == null) return null;

        var window = new Window
        {
            Title = "Wymagany adres IP urządzenia",
            Width = 360,
            Height = 180,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Avalonia.Media.Brush.Parse("#1E1E1E")
        };

        var textBlock = new TextBlock
        {
            Text = "Wpisz aktualny adres IP telefonu:",
            Foreground = Avalonia.Media.Brushes.White,
            Margin = new Avalonia.Thickness(15, 15, 15, 5)
        };

        var textBox = new TextBox
        {
            Watermark = "np. 192.168.1.50",
            Text = _activeDeviceIp,
            Margin = new Avalonia.Thickness(15, 0, 15, 15),
            Background = Avalonia.Media.Brush.Parse("#2C2C2C"),
            Foreground = Avalonia.Media.Brushes.White,
            CaretBrush = Avalonia.Media.Brushes.White
        };

        var button = new Button
        {
            Content = "Połącz",
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Avalonia.Thickness(15, 0, 15, 15),
            Background = Avalonia.Media.Brush.Parse("#1E88E5"),
            Foreground = Avalonia.Media.Brushes.White
        };

        string? result = null;
        button.Click += (_, _) =>
        {
            result = textBox.Text;
            window.Close();
        };

        window.Content = new StackPanel
        {
            Children =
            {
                textBlock,
                textBox,
                button
            }
        };

        await window.ShowDialog(desktop.MainWindow);
        return result;
    }

    /// <summary>
    /// Asynchronously fetches files and directories via WebDAV PROPFIND (Port 5001).
    /// Prefers &lt;d:displayname&gt;, decodes percent-encoded &lt;d:href&gt; paths,
    /// and treats HTTP 403 as an Android Scoped Storage folder restriction rather than a disconnect.
    /// </summary>
    [RelayCommand]
    public async Task LoadFilesAsync(string path)
    {
        try
        {
            string targetPath = string.IsNullOrWhiteSpace(path) ? "/" : path;
            string encodedTarget = EncodeWebDavPath(targetPath);

            string currentIp = await GetDeviceIpAsync();
            if (string.IsNullOrEmpty(currentIp))
            {
                SetStatus($"Nie znaleziono telefonu w sieci. {NetworkErrorHelper.Android17LocalNetworkHint}", isError: true);
                return;
            }

            var clientParams = new WebDavClientParams
            {
                BaseAddress = new Uri($"http://{currentIp}:5001/"),
                Timeout = TimeSpan.FromSeconds(10)
            };

            using var client = new WebDavClient(clientParams);
            Console.WriteLine($"[WebDAV] Sending PROPFIND for path: {encodedTarget}");

            var result = await client.Propfind(encodedTarget);

            if (result.IsSuccessful)
            {
                string normalizedTarget = NormalizePath(targetPath);
                var newCollection = new ObservableCollection<PhoneFileItem>();

                foreach (var res in result.Resources)
                {
                    if (string.IsNullOrWhiteSpace(res.Uri)) continue;

                    string rawPath;
                    if (Uri.TryCreate(res.Uri, UriKind.Absolute, out var absUri))
                    {
                        rawPath = absUri.AbsolutePath;
                    }
                    else
                    {
                        rawPath = res.Uri;
                    }

                    string decodedPath = Uri.UnescapeDataString(rawPath);
                    string normalizedEntry = NormalizePath(decodedPath);

                    // Skip the queried directory itself
                    if (string.Equals(normalizedEntry, normalizedTarget, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    bool isDir = res.IsCollection || decodedPath.EndsWith('/');
                    string fallbackName = decodedPath.TrimEnd('/').Split('/').LastOrDefault() ?? "Nieznany";
                    string displayName = !string.IsNullOrWhiteSpace(res.DisplayName)
                        ? res.DisplayName.Trim()
                        : fallbackName;

                    newCollection.Add(new PhoneFileItem
                    {
                        Name = displayName,
                        RelativePath = isDir
                            ? (decodedPath.EndsWith('/') ? decodedPath : decodedPath + "/")
                            : decodedPath,
                        IsDirectory = isDir,
                        SizeBytes = res.ContentLength ?? 0,
                        LastModified = res.LastModifiedDate.HasValue
                            ? new DateTimeOffset(res.LastModifiedDate.Value)
                            : null
                    });
                }

                // Sort directories first, then files alphabetically
                var sorted = new ObservableCollection<PhoneFileItem>(
                    newCollection
                        .OrderByDescending(f => f.IsDirectory)
                        .ThenBy(f => f.Name, StringComparer.OrdinalIgnoreCase));

                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    CurrentPath = targetPath;
                    Files = sorted;
                    StatusMessage = string.Empty;
                    IsErrorStatus = false;
                });

                Console.WriteLine($"[WebDAV] Successfully loaded {sorted.Count} items.");
            }
            else if (result.StatusCode == (int)HttpStatusCode.Forbidden)
            {
                Console.WriteLine($"[WebDAV] HTTP 403 Forbidden for '{targetPath}' (Android Scoped Storage).");
                SetStatus(
                    $"Brak uprawnień do folderu \"{targetPath}\" (HTTP 403 Forbidden — ograniczenie Android Scoped Storage). Połączenie z telefonem pozostaje aktywne.",
                    isError: true);
            }
            else
            {
                Console.WriteLine($"[WebDAV] PROPFIND failed: {result.StatusCode} - {result.Description}");
                SetStatus($"Nie udało się otworzyć folderu (HTTP {result.StatusCode}: {result.Description}).", isError: true);
            }
        }
        catch (Exception ex)
        {
            string msg = NetworkErrorHelper.FormatConnectionError("Błąd odczytu plików WebDAV", ex);
            Console.WriteLine($"[WebDAV Error] LoadFilesAsync: {ex.GetType().Name} - {ex.Message}");
            SetStatus(msg, isError: true);
        }
    }

    /// <summary>
    /// Creates a new folder in CurrentPath via WebDAV MKCOL (Port 5001).
    /// </summary>
    [RelayCommand]
    private async Task CreateFolderAsync()
    {
        string folderName = NewFolderName?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(folderName))
        {
            SetStatus("Wpisz nazwę nowego folderu.", isError: true);
            return;
        }

        if (folderName.Contains('/') || folderName.Contains('\\') || folderName == ".." || folderName == ".")
        {
            SetStatus("Nieprawidłowa nazwa folderu.", isError: true);
            return;
        }

        try
        {
            string currentIp = await GetDeviceIpAsync();
            if (string.IsNullOrEmpty(currentIp)) return;

            var clientParams = new WebDavClientParams
            {
                BaseAddress = new Uri($"http://{currentIp}:5001/"),
                Timeout = TimeSpan.FromSeconds(10)
            };

            string baseDir = CurrentPath.EndsWith('/') ? CurrentPath : CurrentPath + "/";
            string encodedTarget = EncodeWebDavPath(baseDir + folderName + "/");

            using var client = new WebDavClient(clientParams);
            var response = await client.Mkcol(encodedTarget);

            if (response.IsSuccessful)
            {
                NewFolderName = string.Empty;
                IsCreateFolderVisible = false;
                SetStatus($"Utworzono folder „{folderName}”.", isError: false);
                await LoadFilesAsync(CurrentPath);
            }
            else if (response.StatusCode == (int)HttpStatusCode.Forbidden)
            {
                SetStatus(
                    $"Brak uprawnień do utworzenia folderu „{folderName}” (HTTP 403 — ograniczenie Android Scoped Storage).",
                    isError: true);
            }
            else
            {
                SetStatus($"Nie udało się utworzyć folderu (HTTP {response.StatusCode}: {response.Description}).", isError: true);
            }
        }
        catch (Exception ex)
        {
            SetStatus(NetworkErrorHelper.FormatConnectionError("Błąd tworzenia folderu", ex), isError: true);
        }
    }

    /// <summary>
    /// Deletes the selected file or folder via WebDAV DELETE (Port 5001).
    /// </summary>
    [RelayCommand]
    private async Task DeleteSelectedItemAsync()
    {
        if (SelectedFile == null)
            return;

        var target = SelectedFile;

        try
        {
            string currentIp = await GetDeviceIpAsync();
            if (string.IsNullOrEmpty(currentIp)) return;

            var clientParams = new WebDavClientParams
            {
                BaseAddress = new Uri($"http://{currentIp}:5001/"),
                Timeout = TimeSpan.FromSeconds(15)
            };

            string encodedTarget = EncodeWebDavPath(target.RelativePath);
            using var client = new WebDavClient(clientParams);
            var response = await client.Delete(encodedTarget);

            if (response.IsSuccessful)
            {
                SelectedFile = null;
                SetStatus($"Usunięto „{target.Name}”.", isError: false);
                await LoadFilesAsync(CurrentPath);
            }
            else if (response.StatusCode == (int)HttpStatusCode.Forbidden)
            {
                SetStatus(
                    $"Brak uprawnień do usunięcia „{target.Name}” (HTTP 403 — ograniczenie Android Scoped Storage).",
                    isError: true);
            }
            else
            {
                SetStatus($"Nie udało się usunąć „{target.Name}” (HTTP {response.StatusCode}: {response.Description}).", isError: true);
            }
        }
        catch (Exception ex)
        {
            SetStatus(NetworkErrorHelper.FormatConnectionError("Błąd usuwania pliku", ex), isError: true);
        }
    }

    /// <summary>
    /// Fetches accurate Content-Length and Last-Modified headers for a selected file via HTTP HEAD.
    /// </summary>
    private async Task FetchFileMetadataAsync(PhoneFileItem file)
    {
        if (file.IsDirectory || string.IsNullOrWhiteSpace(_activeDeviceIp))
            return;

        try
        {
            string encodedPath = EncodeWebDavPath(file.RelativePath);
            string url = $"http://{_activeDeviceIp}:5001{encodedPath}";
            using var req = new HttpRequestMessage(HttpMethod.Head, url);
            using var res = await HeadHttpClient.SendAsync(req);

            if (res.IsSuccessStatusCode)
            {
                long? contentLength = res.Content.Headers.ContentLength;
                DateTimeOffset? lastMod = res.Content.Headers.LastModified;

                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    if (contentLength.HasValue)
                    {
                        file.SizeBytes = contentLength.Value;
                    }
                    if (lastMod.HasValue)
                    {
                        file.LastModified = lastMod.Value;
                    }
                });
            }
            else if (res.StatusCode == HttpStatusCode.Forbidden)
            {
                SetStatus(
                    $"Brak uprawnień do odczytu metadanych „{file.Name}” (HTTP 403 — Android Scoped Storage).",
                    isError: true);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[WebDAV HEAD] Failed for '{file.Name}': {ex.Message}");
        }
    }

    /// <summary>
    /// Downloads selected file using WebDAV GET (Port 5001).
    /// </summary>
    [RelayCommand]
    private async Task DownloadFileAsync()
    {
        if (SelectedFile == null || SelectedFile.IsDirectory)
            return;

        try
        {
            var mainWindow = Avalonia.Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop ? desktop.MainWindow : null;
            if (mainWindow == null) return;

            var dialog = new Avalonia.Platform.Storage.FilePickerSaveOptions
            {
                Title = "Zapisz plik z telefonu",
                SuggestedFileName = SelectedFile.Name
            };

            var fileResult = await mainWindow.StorageProvider.SaveFilePickerAsync(dialog);
            if (fileResult != null)
            {
                string currentIp = await GetDeviceIpAsync();
                if (string.IsNullOrEmpty(currentIp)) return;

                var clientParams = new WebDavClientParams
                {
                    BaseAddress = new Uri($"http://{currentIp}:5001/"),
                    Timeout = TimeSpan.FromMinutes(5)
                };

                using var client = new WebDavClient(clientParams);
                string encodedPath = EncodeWebDavPath(SelectedFile.RelativePath);
                var response = await client.GetRawFile(encodedPath);

                if (response.IsSuccessful)
                {
                    await using var destinationStream = await fileResult.OpenWriteAsync();
                    await response.Stream.CopyToAsync(destinationStream);
                    SetStatus($"Pobrano plik „{SelectedFile.Name}”.", isError: false);
                }
                else if (response.StatusCode == (int)HttpStatusCode.Forbidden)
                {
                    SetStatus(
                        $"Brak uprawnień do pobrania „{SelectedFile.Name}” (HTTP 403 — Android Scoped Storage).",
                        isError: true);
                }
                else
                {
                    SetStatus($"Nie udało się pobrać pliku (HTTP {response.StatusCode}).", isError: true);
                }
            }
        }
        catch (Exception ex)
        {
            SetStatus(NetworkErrorHelper.FormatConnectionError("Błąd pobierania pliku", ex), isError: true);
        }
    }

    /// <summary>
    /// Uploads a local file using WebDAV PUT (Port 5001).
    /// </summary>
    [RelayCommand]
    private async Task UploadFileAsync()
    {
        try
        {
            var mainWindow = Avalonia.Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop ? desktop.MainWindow : null;
            if (mainWindow == null) return;

            var dialog = new Avalonia.Platform.Storage.FilePickerOpenOptions
            {
                Title = "Wybierz plik do wysłania na telefon",
                AllowMultiple = false
            };

            var files = await mainWindow.StorageProvider.OpenFilePickerAsync(dialog);
            if (files.Count > 0)
            {
                var file = files[0];
                string fileName = file.Name;

                string currentIp = await GetDeviceIpAsync();
                if (string.IsNullOrEmpty(currentIp)) return;

                var clientParams = new WebDavClientParams
                {
                    BaseAddress = new Uri($"http://{currentIp}:5001/"),
                    Timeout = TimeSpan.FromMinutes(5)
                };

                using var client = new WebDavClient(clientParams);
                string remotePath = (CurrentPath.EndsWith('/') ? CurrentPath : CurrentPath + "/") + fileName;
                string encodedRemote = EncodeWebDavPath(remotePath);

                await using var readStream = await file.OpenReadAsync();
                var response = await client.PutFile(encodedRemote, readStream);

                if (response.IsSuccessful)
                {
                    SetStatus($"Wysłano plik „{fileName}”.", isError: false);
                    Refresh();
                }
                else if (response.StatusCode == (int)HttpStatusCode.Forbidden)
                {
                    SetStatus(
                        $"Brak uprawnień do zapisu w folderze „{CurrentPath}” (HTTP 403 — Android Scoped Storage).",
                        isError: true);
                }
                else
                {
                    SetStatus($"Nie udało się wysłać pliku (HTTP {response.StatusCode}).", isError: true);
                }
            }
        }
        catch (Exception ex)
        {
            SetStatus(NetworkErrorHelper.FormatConnectionError("Błąd wysyłania pliku", ex), isError: true);
        }
    }

    public async Task DownloadSelectedFileToPathAsync(string destinationPath)
    {
        if (SelectedFile == null || SelectedFile.IsDirectory) return;

        try
        {
            string currentIp = await GetDeviceIpAsync();
            if (string.IsNullOrEmpty(currentIp)) return;

            var clientParams = new WebDavClientParams
            {
                BaseAddress = new Uri($"http://{currentIp}:5001/"),
                Timeout = TimeSpan.FromMinutes(5)
            };

            using var client = new WebDavClient(clientParams);
            var response = await client.GetRawFile(EncodeWebDavPath(SelectedFile.RelativePath));

            if (response.IsSuccessful)
            {
                await using var destinationStream = File.Create(destinationPath);
                await response.Stream.CopyToAsync(destinationStream);
            }
            else if (response.StatusCode == (int)HttpStatusCode.Forbidden)
            {
                SetStatus($"Brak uprawnień do pobrania „{SelectedFile.Name}” (HTTP 403).", isError: true);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[DragDrop Error] Download failed: {ex.Message}");
        }
    }

    public async Task UploadFileFromPathAsync(string localFilePath)
    {
        if (!File.Exists(localFilePath)) return;

        try
        {
            string currentIp = await GetDeviceIpAsync();
            if (string.IsNullOrEmpty(currentIp)) return;

            var clientParams = new WebDavClientParams
            {
                BaseAddress = new Uri($"http://{currentIp}:5001/"),
                Timeout = TimeSpan.FromMinutes(5)
            };

            using var client = new WebDavClient(clientParams);
            string fileName = Path.GetFileName(localFilePath);
            string remotePath = (CurrentPath.EndsWith('/') ? CurrentPath : CurrentPath + "/") + fileName;

            await using var readStream = File.OpenRead(localFilePath);
            var response = await client.PutFile(EncodeWebDavPath(remotePath), readStream);

            if (response.IsSuccessful)
            {
                Refresh();
            }
            else if (response.StatusCode == (int)HttpStatusCode.Forbidden)
            {
                SetStatus($"Brak uprawnień do zapisu „{fileName}” (HTTP 403 — Android Scoped Storage).", isError: true);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[DragDrop Error] Upload failure: {ex.Message}");
        }
    }

    [RelayCommand]
    private void NavigateUp()
    {
        if (CurrentPath == "/" || string.IsNullOrEmpty(CurrentPath))
            return;

        var parts = CurrentPath.TrimEnd('/').Split('/');
        if (parts.Length <= 1)
        {
            _ = LoadFilesAsync("/");
            return;
        }

        var newPath = string.Join("/", parts, 0, parts.Length - 1);
        _ = LoadFilesAsync(string.IsNullOrEmpty(newPath) ? "/" : newPath);
    }

    [RelayCommand]
    private void Refresh()
    {
        _ = LoadFilesAsync(CurrentPath);
    }

    partial void OnSelectedFileChanged(PhoneFileItem? value)
    {
        if (value == null) return;

        if (value.IsDirectory)
        {
            _ = LoadFilesAsync(value.RelativePath);
            SelectedFile = null;
        }
        else
        {
            Console.WriteLine($"[WebDAV] Selected file: {value.Name} ({value.FormattedSize})");
            _ = FetchFileMetadataAsync(value);
        }
    }
}
