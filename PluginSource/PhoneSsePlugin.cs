using System;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using phonetolinux.Services;

namespace phonetolinux.Plugins;

/// <summary>
/// Data Transfer Object representing incoming events from the Android SSE stream.
/// </summary>
public class PhoneEventDto
{
    [JsonPropertyName("event")]
    public string EventType { get; set; } = string.Empty;

    [JsonPropertyName("number")]
    public string Number { get; set; } = string.Empty;

    [JsonPropertyName("sender")]
    public string Sender { get; set; } = string.Empty;

    [JsonPropertyName("message")]
    public string Message { get; set; } = string.Empty;
}

/// <summary>
/// Plugin implementation responsible for maintaining the Server-Sent Events (SSE) stream
/// connection with the Android device and bridging calls and messages.
/// </summary>
public class PhoneSsePlugin : IPhonetolinuxPlugin
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static readonly int[] ReconnectBackoffSeconds = { 3, 5, 7, 10 };

    public string Name => "PhoneBridge SSE Plugin";
    public string Version => "1.1.0";

    private readonly HttpClient _httpClient = new() { Timeout = Timeout.InfiniteTimeSpan };
    private readonly HttpClient _commandClient = new() { Timeout = TimeSpan.FromSeconds(5) };
    private CancellationTokenSource? _cts;

    private string _targetIp = "127.0.0.1";
    private int _targetPort = 5000;

    public event Action<string, string>? OnCallReceived;
    public event Action<string>? OnCallActive;
    public event Action? OnCallEnded;
    public event Action<string, string>? OnSmsReceived;
    public event Action<bool, string?>? OnConnectionStateChanged;

    /// <summary>
    /// Initializes the SSE background listener loop connecting to the phone.
    /// </summary>
    public void Initialize(string phoneIp, int port = 5000)
    {
        _targetIp = phoneIp.Trim();
        _targetPort = port;

        _cts?.Cancel();
        _cts?.Dispose();
        _cts = new CancellationTokenSource();

        string sseUrl = $"http://{_targetIp}:{_targetPort}/sms_stream";
        Console.WriteLine($"[SSE PLUGIN] Connecting to SSE stream at: {sseUrl}");
        Task.Run(() => ReadSseStreamAsync(sseUrl, _cts.Token));
    }

    /// <summary>
    /// Continuously reads the UTF-8 SSE stream from the Android server with keepalive filtering
    /// and stepped exponential backoff reconnection (3s -> 10s).
    /// </summary>
    private async Task ReadSseStreamAsync(string url, CancellationToken ct)
    {
        int attemptIndex = 0;

        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
                request.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true };

                // Apply a connect/header timeout separate from the infinite stream read timeout
                using var connectCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                connectCts.CancelAfter(TimeSpan.FromSeconds(10));

                using var response = await _httpClient.SendAsync(
                    request,
                    HttpCompletionOption.ResponseHeadersRead,
                    connectCts.Token);

                response.EnsureSuccessStatusCode();
                attemptIndex = 0;
                Console.WriteLine("[SSE PLUGIN] Successfully connected to Android SSE stream.");
                OnConnectionStateChanged?.Invoke(true, null);

                using var stream = await response.Content.ReadAsStreamAsync(ct);
                using var reader = new StreamReader(stream, Encoding.UTF8);

                var dataBuffer = new StringBuilder();

                while (!ct.IsCancellationRequested)
                {
                    string? line = await reader.ReadLineAsync(ct);
                    if (line == null)
                    {
                        // Stream closed by remote server; flush any pending data frame then reconnect
                        FlushBufferedEvent(dataBuffer);
                        break;
                    }

                    // Empty line marks the end of an SSE event frame
                    if (line.Length == 0)
                    {
                        FlushBufferedEvent(dataBuffer);
                        continue;
                    }

                    // Ignore SSE comment / keepalive lines starting with ':' (e.g. ": ping")
                    if (line[0] == ':')
                    {
                        continue;
                    }

                    if (line.StartsWith("data:", StringComparison.Ordinal))
                    {
                        string payloadPart = line.Length > 5 && line[5] == ' '
                            ? line.Substring(6)
                            : line.Substring(5);

                        if (dataBuffer.Length > 0)
                        {
                            dataBuffer.Append('\n');
                        }
                        dataBuffer.Append(payloadPart);

                        // Fast-path dispatch if the single data line is already a complete JSON object
                        string trimmed = dataBuffer.ToString().Trim();
                        if (trimmed.StartsWith('{') && trimmed.EndsWith('}'))
                        {
                            FlushBufferedEvent(dataBuffer);
                        }
                    }
                }

                if (!ct.IsCancellationRequested)
                {
                    int delaySec = ReconnectBackoffSeconds[Math.Min(attemptIndex, ReconnectBackoffSeconds.Length - 1)];
                    attemptIndex = Math.Min(attemptIndex + 1, ReconnectBackoffSeconds.Length - 1);
                    Console.WriteLine($"[SSE PLUGIN] Stream closed by phone. Reconnecting in {delaySec}s...");
                    OnConnectionStateChanged?.Invoke(false, "Połączenie ze strumieniem zdarzeń zostało przerwane. Wznawianie...");
                    await Task.Delay(TimeSpan.FromSeconds(delaySec), ct);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                int delaySec = ReconnectBackoffSeconds[Math.Min(attemptIndex, ReconnectBackoffSeconds.Length - 1)];
                attemptIndex = Math.Min(attemptIndex + 1, ReconnectBackoffSeconds.Length - 1);

                string userHint = NetworkErrorHelper.IsTimeoutOrUnreachable(ex)
                    ? $"Brak połączenia ze strumieniem zdarzeń. {NetworkErrorHelper.Android17LocalNetworkHint}"
                    : $"Błąd połączenia SSE: {ex.Message}";

                Console.WriteLine($"[SSE CONNECTION ERROR] {ex.Message}. Reconnecting in {delaySec} seconds...");
                OnConnectionStateChanged?.Invoke(false, userHint);

                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(delaySec), ct);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
    }

    private void FlushBufferedEvent(StringBuilder dataBuffer)
    {
        if (dataBuffer.Length == 0)
            return;

        string jsonPayload = dataBuffer.ToString().Trim();
        dataBuffer.Clear();

        if (string.IsNullOrWhiteSpace(jsonPayload))
            return;

        try
        {
            var phoneEvent = JsonSerializer.Deserialize<PhoneEventDto>(jsonPayload, JsonOptions);
            if (phoneEvent != null && !string.IsNullOrWhiteSpace(phoneEvent.EventType))
            {
                Console.WriteLine($"[SSE PARSED] Event: '{phoneEvent.EventType}', Number: '{phoneEvent.Number}', Sender: '{phoneEvent.Sender}'");
                DispatchEvent(phoneEvent);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[SSE PARSE ERROR] Failed to deserialize JSON: '{jsonPayload}' -> {ex.Message}");
        }
    }

    /// <summary>
    /// Dispatches incoming parsed events to their respective registered event handlers.
    /// </summary>
    private void DispatchEvent(PhoneEventDto ev)
    {
        switch (ev.EventType.Trim().ToLowerInvariant())
        {
            case "incoming_call":
                OnCallReceived?.Invoke(ev.Number ?? string.Empty, ev.Sender ?? string.Empty);
                break;

            case "call_active":
                OnCallActive?.Invoke(ev.Number ?? string.Empty);
                break;

            case "call_ended":
                OnCallEnded?.Invoke();
                break;

            case "incoming_sms":
                OnSmsReceived?.Invoke(ev.Sender ?? string.Empty, ev.Message ?? string.Empty);
                break;
        }
    }

    /// <summary>
    /// Sends an HTTP GET command to the phone to answer the active incoming call.
    /// </summary>
    public async Task<bool> AnswerCallAsync()
    {
        try
        {
            using var res = await _commandClient.GetAsync($"http://{_targetIp}:{_targetPort}/call?action=answer");
            return res.IsSuccessStatusCode;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[SSE PLUGIN] AnswerCallAsync error: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// Sends an HTTP GET command to the phone to reject/end the active incoming call.
    /// </summary>
    public async Task<bool> RejectCallAsync()
    {
        try
        {
            using var res = await _commandClient.GetAsync($"http://{_targetIp}:{_targetPort}/call?action=reject");
            return res.IsSuccessStatusCode;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[SSE PLUGIN] RejectCallAsync error: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// Shuts down the background listener and cancels active network tasks.
    /// </summary>
    public void Shutdown()
    {
        _cts?.Cancel();
    }
}
