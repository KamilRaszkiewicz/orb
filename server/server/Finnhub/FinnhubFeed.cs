using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Orb.Server.Configuration;
using Orb.Server.Ingestion;

namespace Orb.Server.Finnhub;

/// <summary>
/// Owns the single WebSocket connection to the Finnhub trade feed. This is the
/// boundary of the ingestion layer: it knows nothing about candles, storage or
/// presentation — it just emits normalised <see cref="Trade"/> ticks and lets
/// callers manage a set of subscribed symbols. Reconnects with backoff and
/// re-subscribes the full desired set on every (re)connect.
/// </summary>
public sealed class FinnhubFeed(IOptions<FinnhubOptions> options, ILogger<FinnhubFeed> logger)
{
    private readonly FinnhubOptions _opts = options.Value;

    // Desired subscriptions, independent of connection state.
    private readonly ConcurrentDictionary<string, byte> _symbols = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _sendLock = new(1, 1);

    private ClientWebSocket? _socket;

    /// <summary>Raised on the receive loop thread whenever trades arrive.</summary>
    public event Action<IReadOnlyList<Trade>>? TradesReceived;

    public async Task SubscribeAsync(string symbol, CancellationToken ct = default)
    {
        if (_symbols.TryAdd(symbol, 0))
            await SendCommandAsync("subscribe", symbol, ct);
    }

    public async Task UnsubscribeAsync(string symbol, CancellationToken ct = default)
    {
        if (_symbols.TryRemove(symbol, out _))
            await SendCommandAsync("unsubscribe", symbol, ct);
    }

    /// <summary>Connect/receive/reconnect loop. Runs until <paramref name="ct"/> is cancelled.</summary>
    public async Task RunAsync(CancellationToken ct)
    {
        var backoff = TimeSpan.FromSeconds(1);
        var maxBackoff = TimeSpan.FromSeconds(30);

        while (!ct.IsCancellationRequested)
        {
            try
            {
                await ConnectAndReceiveAsync(ct);
                backoff = TimeSpan.FromSeconds(1); // reset after a clean session
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Finnhub feed disconnected; reconnecting in {Delay}s.", backoff.TotalSeconds);
                try { await Task.Delay(backoff, ct); } catch (OperationCanceledException) { break; }
                backoff = TimeSpan.FromSeconds(Math.Min(maxBackoff.TotalSeconds, backoff.TotalSeconds * 2));
            }
        }
    }

    private async Task ConnectAndReceiveAsync(CancellationToken ct)
    {
        using var socket = new ClientWebSocket();
        var uri = new Uri($"{_opts.WebSocketUrl}?token={_opts.ApiKey}");
        await socket.ConnectAsync(uri, ct);
        _socket = socket;
        logger.LogInformation("Connected to Finnhub feed; re-subscribing {Count} symbols.", _symbols.Count);

        // Re-subscribe everything the system currently wants.
        foreach (var symbol in _symbols.Keys)
            await SendCommandAsync("subscribe", symbol, ct);

        var buffer = new byte[16 * 1024];
        var message = new StringBuilder();

        try
        {
            while (socket.State == WebSocketState.Open && !ct.IsCancellationRequested)
            {
                message.Clear();
                WebSocketReceiveResult result;
                do
                {
                    result = await socket.ReceiveAsync(buffer, ct);
                    if (result.MessageType == WebSocketMessageType.Close)
                    {
                        await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "bye", ct);
                        return;
                    }
                    message.Append(Encoding.UTF8.GetString(buffer, 0, result.Count));
                }
                while (!result.EndOfMessage);

                HandleMessage(message.ToString());
            }
        }
        finally
        {
            _socket = null;
        }
    }

    private void HandleMessage(string json)
    {
        FinnhubSocketMessage? msg;
        try
        {
            msg = JsonSerializer.Deserialize<FinnhubSocketMessage>(json);
        }
        catch (JsonException ex)
        {
            logger.LogDebug(ex, "Unparseable feed message: {Json}", json);
            return;
        }

        if (msg is null || msg.Type != "trade" || msg.Data is null || msg.Data.Count == 0)
            return; // ignore "ping" and control frames

        var trades = new List<Trade>(msg.Data.Count);
        foreach (var t in msg.Data)
            trades.Add(new Trade(t.Symbol, t.Price, t.Volume, t.TimestampMs));

        TradesReceived?.Invoke(trades);
    }

    private async Task SendCommandAsync(string type, string symbol, CancellationToken ct)
    {
        var socket = _socket;
        if (socket is null || socket.State != WebSocketState.Open)
            return; // not connected yet; will be applied on next (re)connect

        var payload = JsonSerializer.SerializeToUtf8Bytes(new { type, symbol });
        await _sendLock.WaitAsync(ct);
        try
        {
            await socket.SendAsync(payload, WebSocketMessageType.Text, endOfMessage: true, ct);
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Failed to send {Type} for {Symbol}.", type, symbol);
        }
        finally
        {
            _sendLock.Release();
        }
    }
}
