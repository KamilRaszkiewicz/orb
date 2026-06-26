using Microsoft.AspNetCore.SignalR;

namespace Orb.Server.Realtime;

/// <summary>Candle pushed to the frontend. Time is unix seconds (lightweight-charts format).</summary>
public sealed record CandleDto(
    string Symbol,
    long Time,
    double Open,
    double High,
    double Low,
    double Close,
    double Volume,
    bool Closed);

/// <summary>A strategy signal pushed to the frontend. Time is unix seconds.</summary>
public sealed record SignalDto(
    string Symbol,
    long Time,
    string Kind,
    double Price,
    string Strategy,
    string Reason);

/// <summary>Strongly-typed client surface the server pushes to.</summary>
public interface IMarketClient
{
    Task Candle(CandleDto candle);
    Task Signal(SignalDto signal);
}

/// <summary>
/// Realtime boundary of the presentation layer. Clients join a group per symbol
/// so they only receive updates for instruments they are charting.
/// </summary>
public sealed class MarketHub : Hub<IMarketClient>
{
    public Task Subscribe(string symbol) =>
        Groups.AddToGroupAsync(Context.ConnectionId, symbol);

    public Task Unsubscribe(string symbol) =>
        Groups.RemoveFromGroupAsync(Context.ConnectionId, symbol);
}
