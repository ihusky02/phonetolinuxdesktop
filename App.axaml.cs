using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using phonetolinux.Services;
using phonetolinux.ViewModels;
using phonetolinux.Views;
using phonetolinux.Security;

namespace phonetolinux;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // Restore saved phoneIp from paired_device.dat if config.json does not have it yet
            if (string.IsNullOrWhiteSpace(PhoneConfig.PhoneIp))
            {
                string pairedIp = DeviceIpResolver.LoadPairedDeviceIp();
                if (!string.IsNullOrWhiteSpace(pairedIp))
                {
                    PhoneConfig.SaveIp(pairedIp);
                }
            }

            if (string.IsNullOrWhiteSpace(PhoneConfig.PhoneIp))
            {
                // Keep app alive during IpConfigWindow -> MainWindow swap
                desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;

                var configWindow = new IpConfigWindow();
                desktop.MainWindow = configWindow;

                configWindow.Closed += (_, _) =>
                {
                    if (!string.IsNullOrWhiteSpace(PhoneConfig.PhoneIp))
                    {
                        var mainWindow = new MainWindow
                        {
                            DataContext = new MainViewModel()
                        };
                        desktop.MainWindow = mainWindow;
                        desktop.ShutdownMode = ShutdownMode.OnLastWindowClose;
                        mainWindow.Show();
                    }
                    else
                    {
                        desktop.Shutdown();
                    }
                };
            }
            else
            {
                // Assign MainWindow synchronously so Avalonia desktop lifetime stays active immediately
                var mainViewModel = new MainViewModel();
                desktop.MainWindow = new MainWindow
                {
                    DataContext = mainViewModel,
                };

                // Run /ping check + UDP 8889 discovery fallback asynchronously in background
                _ = Task.Run(async () =>
                {
                    try
                    {
                        bool savedReachable = await DeviceIpResolver.PingPhoneAsync(PhoneConfig.PhoneIp);
                        if (!savedReachable && !string.IsNullOrWhiteSpace(PhoneConfig.PairingSecret))
                        {
                            var autoIpService = new AutochangeIP();
                            string? discoveredIp = await autoIpService.DiscoverPhoneIpAsync(PhoneConfig.PairingSecret, timeoutMs: 2000);
                            if (!string.IsNullOrWhiteSpace(discoveredIp) &&
                                !string.Equals(discoveredIp, PhoneConfig.PhoneIp, StringComparison.Ordinal))
                            {
                                PhoneConfig.SaveIp(discoveredIp);
                                Dispatcher.UIThread.Post(() =>
                                {
                                    mainViewModel.ConnectedDeviceIp = discoveredIp;
                                    _ = mainViewModel.RefreshDeviceInfoAsync();
                                });
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"[STARTUP IP DISCOVERY] {ex.Message}");
                    }
                });
            }
        }

        base.OnFrameworkInitializationCompleted();
    }
}
