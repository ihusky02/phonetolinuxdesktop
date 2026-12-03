using System;
using System.Diagnostics;
using PhoneToLinux.Core;

namespace phonetolinux.Services
{
    /// <summary>
    /// Plugin responsible for displaying native Linux desktop notifications
    /// using notify-send with a gdbus fallback (for Snap/sandboxed desktops).
    /// </summary>
    public class LinuxNotificationPlugin : IPhonePlugin
    {
        public string Endpoint => "/notification";

        public string Execute(string queryParams)
        {
            return $"{{\"status\":\"LinuxNotificationPlugin active\", \"query\":\"{queryParams}\"}}";
        }

        public void ShowNotification(string title, string message, string icon = "dialog-information", string urgency = "normal")
        {
            if (string.IsNullOrWhiteSpace(title) && string.IsNullOrWhiteSpace(message))
                return;

            if (TryNotifySend(title, message, icon, urgency))
                return;

            TryGdbusNotify(title, message, icon, urgency);
        }

        private static bool TryNotifySend(string title, string message, string icon, string urgency)
        {
            try
            {
                var startInfo = new ProcessStartInfo
                {
                    FileName = "notify-send",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                startInfo.ArgumentList.Add("--app-name=PhoneToLinux");
                startInfo.ArgumentList.Add($"--icon={icon}");
                startInfo.ArgumentList.Add($"--urgency={urgency}");
                startInfo.ArgumentList.Add(title ?? string.Empty);
                startInfo.ArgumentList.Add(message ?? string.Empty);

                using var process = Process.Start(startInfo);
                if (process == null) return false;
                process.WaitForExit(2000);

                if (process.ExitCode == 0)
                {
                    Console.WriteLine($"[NOTIFICATION] System notification sent: {title} - {message}");
                    return true;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[NOTIFICATION] notify-send unavailable ({ex.Message}), trying gdbus fallback...");
            }

            return false;
        }

        private static void TryGdbusNotify(string title, string message, string icon, string urgency)
        {
            try
            {
                byte urgencyByte = urgency.ToLowerInvariant() switch
                {
                    "low" => 0,
                    "critical" => 2,
                    _ => 1
                };

                var startInfo = new ProcessStartInfo
                {
                    FileName = "gdbus",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                startInfo.ArgumentList.Add("call");
                startInfo.ArgumentList.Add("--session");
                startInfo.ArgumentList.Add("--dest");
                startInfo.ArgumentList.Add("org.freedesktop.Notifications");
                startInfo.ArgumentList.Add("--object-path");
                startInfo.ArgumentList.Add("/org/freedesktop/Notifications");
                startInfo.ArgumentList.Add("--method");
                startInfo.ArgumentList.Add("org.freedesktop.Notifications.Notify");
                startInfo.ArgumentList.Add("PhoneToLinux");
                startInfo.ArgumentList.Add("0");
                startInfo.ArgumentList.Add(icon);
                startInfo.ArgumentList.Add(title ?? string.Empty);
                startInfo.ArgumentList.Add(message ?? string.Empty);
                startInfo.ArgumentList.Add("[]");
                startInfo.ArgumentList.Add($"{{\"urgency\": <byte {urgencyByte}>}}");
                startInfo.ArgumentList.Add("5000");

                using var process = Process.Start(startInfo);
                process?.WaitForExit(2000);
                Console.WriteLine($"[NOTIFICATION] Sent via gdbus: {title} - {message}");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[NOTIFICATION ERROR] Failed to display system notification: {ex.Message}");
            }
        }
    }
}
