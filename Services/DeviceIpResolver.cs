using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using phonetolinux.Security;
using PhoneToLinux.Security;

namespace phonetolinux.Services;

/// <summary>
/// Service providing dynamic auto-detection and resolution of the phone's IP address on the local network.
/// Supports saved IP + GET /ping fallback, signed UDP 8889 discovery, paired_device.dat, and subnet scan.
/// </summary>
public static class DeviceIpResolver
{
    private static readonly byte[] MasterKey = SHA256.HashData(Encoding.UTF8.GetBytes("PhoneToLinux_MasterKey2026_Salt"));
    private static readonly HttpClient PingHttpClient = new() { Timeout = TimeSpan.FromMilliseconds(1200) };

    /// <summary>
    /// Attempts to automatically resolve the phone's IP address:
    /// 1. Saved IP in PhoneConfig via GET /ping (port 5000) or TCP 5001/5000
    /// 2. Paired device IP in paired_device.dat via GET /ping or TCP 5001/5000
    /// 3. Authenticated UDP broadcast discovery on port 8889 (when pairingSecret exists)
    /// 4. Local IPv4 subnet scan on ports 5001/5000
    /// 5. Fallback to cached/paired IP
    /// </summary>
    public static async Task<string> ResolvePhoneIpAsync()
    {
        // 1. Check cached IP in PhoneConfig (GET /ping fallback first)
        string cachedIp = PhoneConfig.PhoneIp;
        if (!string.IsNullOrWhiteSpace(cachedIp) && await IsPhoneReachableAsync(cachedIp, 400))
        {
            return cachedIp;
        }

        // 2. Check IP from encrypted paired_device.dat file
        string pairedIp = LoadPairedDeviceIp();
        if (!string.IsNullOrWhiteSpace(pairedIp) && pairedIp != cachedIp)
        {
            if (await IsPhoneReachableAsync(pairedIp, 500))
            {
                PhoneConfig.SaveIp(pairedIp);
                return pairedIp;
            }
        }

        // 3. Try authenticated UDP discovery on port 8889 if pairingSecret is configured
        string secret = PhoneConfig.PairingSecret;
        if (!string.IsNullOrWhiteSpace(secret))
        {
            var udpDiscovery = new AutochangeIP();
            string? udpIp = await udpDiscovery.DiscoverPhoneIpAsync(secret, timeoutMs: 1500);
            if (!string.IsNullOrWhiteSpace(udpIp) && await IsPhoneReachableAsync(udpIp, 500))
            {
                PhoneConfig.SaveIp(udpIp);
                return udpIp;
            }
        }

        // 4. Perform fast subnet auto-scan on port 5001 (WebDAV) and port 5000 (API)
        string scannedIp = await ScanSubnetForPhoneAsync();
        if (!string.IsNullOrWhiteSpace(scannedIp))
        {
            PhoneConfig.SaveIp(scannedIp);
            return scannedIp;
        }

        // 5. Fallback to cached/paired IP even if unreachable right now
        if (!string.IsNullOrWhiteSpace(cachedIp)) return cachedIp;
        if (!string.IsNullOrWhiteSpace(pairedIp)) return pairedIp;

        return string.Empty;
    }

    /// <summary>
    /// Verifies phone reachability via GET http://&lt;ip&gt;:5000/ping, with fallback to TCP 5001/5000 probe.
    /// </summary>
    public static async Task<bool> IsPhoneReachableAsync(string ip, int tcpTimeoutMs = 400)
    {
        if (await PingPhoneAsync(ip))
            return true;

        return await TestPortAsync(ip, 5001, tcpTimeoutMs) || await TestPortAsync(ip, 5000, tcpTimeoutMs);
    }

    /// <summary>
    /// Calls GET http://&lt;ip&gt;:5000/ping to confirm the PhoneToLinux Android server is alive.
    /// </summary>
    public static async Task<bool> PingPhoneAsync(string ip)
    {
        if (string.IsNullOrWhiteSpace(ip)) return false;

        try
        {
            using var response = await PingHttpClient.GetAsync($"http://{ip.Trim()}:{PhoneConfig.Port}/ping");
            return response.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Reads and decrypts paired_device.dat to extract phoneIp if available.
    /// </summary>
    public static string LoadPairedDeviceIp()
    {
        try
        {
            string storageDir = PhoneConfig.GetStorageDirectory();
            string targetPath = Path.Combine(storageDir, "paired_device.dat");

            if (File.Exists(targetPath))
            {
                var storageService = new SecureStorageService(MasterKey);
                string decryptedPayload = storageService.ReadAndDecrypt(targetPath);
                using var jsonDoc = JsonDocument.Parse(decryptedPayload);
                if (jsonDoc.RootElement.TryGetProperty("phoneIp", out var ipProp))
                {
                    return ipProp.GetString() ?? "";
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[IpResolver] Could not read paired device IP: {ex.Message}");
        }
        return string.Empty;
    }

    public static async Task<bool> TestPortAsync(string ip, int port, int timeoutMs = 300)
    {
        try
        {
            using var client = new TcpClient();
            var connectTask = client.ConnectAsync(ip, port);
            var delayTask = Task.Delay(timeoutMs);

            var completedTask = await Task.WhenAny(connectTask, delayTask);
            if (completedTask == connectTask && client.Connected)
            {
                return true;
            }
        }
        catch { }
        return false;
    }

    private static async Task<string> ScanSubnetForPhoneAsync()
    {
        try
        {
            var localIps = GetLocalIpv4Addresses();
            if (localIps.Count == 0) return string.Empty;

            var tasks = new List<Task<string>>();

            foreach (var localIp in localIps)
            {
                string[] parts = localIp.Split('.');
                if (parts.Length != 4) continue;
                string prefix = $"{parts[0]}.{parts[1]}.{parts[2]}";

                for (int i = 1; i <= 254; i++)
                {
                    string targetIp = $"{prefix}.{i}";
                    if (targetIp == localIp) continue;

                    tasks.Add(Task.Run(async () =>
                    {
                        if (await TestPortAsync(targetIp, 5001, 300) || await TestPortAsync(targetIp, 5000, 300))
                        {
                            return targetIp;
                        }
                        return string.Empty;
                    }));
                }
            }

            while (tasks.Count > 0)
            {
                var finishedTask = await Task.WhenAny(tasks);
                tasks.Remove(finishedTask);
                string resultIp = await finishedTask;
                if (!string.IsNullOrEmpty(resultIp))
                {
                    Console.WriteLine($"[IpResolver] Discovered phone via subnet auto-scan: {resultIp}");
                    return resultIp;
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[IpResolver] Subnet scan error: {ex.Message}");
        }

        return string.Empty;
    }

    private static List<string> GetLocalIpv4Addresses()
    {
        var list = new List<string>();
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;

                var ipProps = ni.GetIPProperties();
                foreach (var addr in ipProps.UnicastAddresses)
                {
                    if (addr.Address.AddressFamily == AddressFamily.InterNetwork)
                    {
                        string ipStr = addr.Address.ToString();
                        if (!ipStr.StartsWith("127."))
                        {
                            list.Add(ipStr);
                        }
                    }
                }
            }
        }
        catch { }
        return list;
    }
}
