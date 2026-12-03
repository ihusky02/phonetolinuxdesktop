using System;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using phonetolinux.ViewModels;
using PhoneToLinux.Security;

namespace phonetolinux.Services
{
    /// <summary>
    /// Lightweight HTTP Listener service handling incoming pairing requests from the Android device.
    /// Stores device metadata (including Fairphone 5 / Android 17 fields), generates a pairingSecret
    /// for signed UDP 8889 discovery, encrypts session data, and triggers UI state transition.
    /// </summary>
    public class PairingListenerService
    {
        private static readonly byte[] MasterKey = SHA256.HashData(Encoding.UTF8.GetBytes("PhoneToLinux_MasterKey2026_Salt"));
        private readonly HttpListener _listener;
        private readonly SecureStorageService _storageService;
        private readonly string _storageDirectory;
        private readonly MainViewModel _mainViewModel;
        private CancellationTokenSource? _cts;

        public PairingListenerService(MainViewModel mainViewModel)
        {
            _mainViewModel = mainViewModel;
            _storageService = new SecureStorageService(MasterKey);

            _storageDirectory = PhoneConfig.GetStorageDirectory();

            _listener = new HttpListener();
        }

        public void StartListening(int port = 5000)
        {
            try
            {
                _listener.Prefixes.Clear();
                _listener.Prefixes.Add($"http://*:{port}/pair/");
                _listener.Start();

                _cts = new CancellationTokenSource();
                Task.Run(() => ListenLoopAsync(_cts.Token));
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[PairingListener] Failed to start listener: {ex.Message}");
            }
        }

        private async Task ListenLoopAsync(CancellationToken token)
        {
            while (!token.IsCancellationRequested && _listener.IsListening)
            {
                try
                {
                    var context = await _listener.GetContextAsync();
                    _ = Task.Run(() => ProcessPairingRequestAsync(context));
                }
                catch (HttpListenerException) when (token.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[PairingListener] Error receiving connection: {ex.Message}");
                }
            }
        }

        private async Task ProcessPairingRequestAsync(HttpListenerContext context)
        {
            var request = context.Request;
            var response = context.Response;

            if (request.HttpMethod != "POST")
            {
                await SendJsonResponseAsync(response, HttpStatusCode.MethodNotAllowed, new
                {
                    status = "INVALID_METHOD",
                    message = "Only POST method is allowed."
                });
                return;
            }

            try
            {
                // Extract real remote IP directly from the network connection socket
                string phoneIp = context.Request.RemoteEndPoint?.Address.MapToIPv4().ToString() ?? string.Empty;

                using var reader = new StreamReader(request.InputStream, Encoding.UTF8);
                string payload = await reader.ReadToEndAsync();

                if (!string.IsNullOrWhiteSpace(payload))
                {
                    // Generate a cryptographically secure pairingSecret for HMAC-signed UDP 8889 discovery
                    string pairingSecret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();

                    try
                    {
                        var jsonNode = JsonNode.Parse(payload);
                        if (jsonNode is JsonObject jsonObj)
                        {
                            if (!string.IsNullOrEmpty(phoneIp))
                            {
                                jsonObj["phoneIp"] = phoneIp;
                            }

                            // Reuse client-supplied secret if present, otherwise store generated secret
                            string? existingSecret = jsonObj["pairingSecret"]?.GetValue<string>();
                            if (!string.IsNullOrWhiteSpace(existingSecret))
                            {
                                pairingSecret = existingSecret.Trim();
                            }
                            else
                            {
                                jsonObj["pairingSecret"] = pairingSecret;
                            }

                            payload = jsonObj.ToJsonString();
                        }
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"[PairingListener] Error parsing dynamic fields: {ex.Message}");
                    }

                    // Persist IP and pairing secret to PhoneConfig as well as encrypted paired_device.dat
                    if (!string.IsNullOrEmpty(phoneIp))
                    {
                        PhoneConfig.SaveIp(phoneIp);
                    }
                    PhoneConfig.SaveSecret(pairingSecret);

                    string targetPath = Path.Combine(_storageDirectory, "paired_device.dat");
                    _storageService.EncryptAndWrite(targetPath, payload);

                    // Return HTTP 200 OK with pairingSecret so Android can store it for UDP 8889 discovery
                    await SendJsonResponseAsync(response, HttpStatusCode.OK, new
                    {
                        status = "SUCCESS",
                        message = "Pairing successful",
                        pairingSecret
                    });

                    Dispatcher.UIThread.Post(() =>
                    {
                        _mainViewModel.Pairing.StatusMessage = "Parowanie zakończone pomyślnie!";
                        _mainViewModel.OnPairingCompleted();
                    });

                    StopListening();
                    return;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[PairingListener] Error processing payload: {ex.Message}");
            }

            await SendJsonResponseAsync(response, HttpStatusCode.BadRequest, new
            {
                status = "FAILED",
                message = "Pairing failed"
            });

            Dispatcher.UIThread.Post(() =>
            {
                _mainViewModel.Pairing.StatusMessage = "Parowanie nie powiodło się! Spróbuj ponownie wpisać kod PIN.";
            });
        }

        private static async Task SendJsonResponseAsync(HttpListenerResponse response, HttpStatusCode statusCode, object body)
        {
            string json = JsonSerializer.Serialize(body);
            byte[] responseBuffer = Encoding.UTF8.GetBytes(json);
            response.ContentType = "application/json; charset=utf-8";
            response.ContentLength64 = responseBuffer.Length;
            response.StatusCode = (int)statusCode;
            await response.OutputStream.WriteAsync(responseBuffer, 0, responseBuffer.Length);
            response.Close();
        }

        public void StopListening()
        {
            _cts?.Cancel();
            if (_listener.IsListening)
            {
                _listener.Stop();
            }
        }
    }
}
