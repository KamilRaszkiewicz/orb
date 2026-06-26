using Orb.Server.Ingestion;

namespace Orb.Server.Analysis;

public enum SignalKind { EnterLong, EnterShort, ExitLong, ExitShort }

/// <summary>
/// A decision emitted by a strategy. This is the atomic unit of the trade log:
/// the same record is persisted live and produced during backtests.
/// </summary>
public readonly record struct Signal(
    string Symbol,
    long TimeMs,
    SignalKind Kind,
    double Price,
    string Strategy,
    string Reason);

/// <summary>
/// A trading strategy: a deterministic, stateful function over a stream of closed
/// candles. The same instance type runs live (fed by the realtime aggregator) and
/// in backtests (fed from storage), guaranteeing parity between the two. Acts only
/// on closed candles so a forming bar can never produce a flickering signal.
/// </summary>
public interface IStrategy
{
    /// <summary>Human-readable instance label, e.g. "ORB(15m)" or "EMA 9/21".</summary>
    string Name { get; }

    IEnumerable<Signal> OnClosedCandle(Candle candle);
}
