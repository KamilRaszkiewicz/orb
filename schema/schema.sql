-- ORB — PostgreSQL + TimescaleDB schema
--
-- Run once against an empty database (psql -f schema/schema.sql), or let
-- docker-compose apply it automatically on first start (it is mounted into the
-- TimescaleDB image's /docker-entrypoint-initdb.d).
--
-- Design: RAW trades go into a Timescale hypertable; OHLCV candles are NOT
-- stored — they are a continuous aggregate computed from the raw trades. Normal
-- relational data (watchlist, strategy config, signal log) lives in plain tables.
-- Everything here is idempotent.

CREATE EXTENSION IF NOT EXISTS timescaledb;

-- =====================================================================
-- Normal relational tables
-- =====================================================================

CREATE TABLE IF NOT EXISTS tickers (
    symbol           TEXT   PRIMARY KEY,
    description      TEXT   NOT NULL DEFAULT '',
    exchange         TEXT   NOT NULL DEFAULT '',
    currency         TEXT   NOT NULL DEFAULT '',
    added_at_unix_ms BIGINT NOT NULL DEFAULT 0
);

-- Per-ticker strategy configuration. Parameters are JSON so new strategy types
-- need no schema change.
CREATE TABLE IF NOT EXISTS strategy_configs (
    id            BIGINT  GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    symbol        TEXT    NOT NULL,
    strategy_type TEXT    NOT NULL,
    enabled       BOOLEAN NOT NULL DEFAULT TRUE,
    params_json   TEXT    NOT NULL DEFAULT '{}'
);
CREATE INDEX IF NOT EXISTS ix_strategy_configs_symbol ON strategy_configs (symbol);

-- Persisted strategy signals — the trade log.
CREATE TABLE IF NOT EXISTS signals (
    id       BIGINT           GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    symbol   TEXT             NOT NULL,
    time_ms  BIGINT           NOT NULL,
    kind     TEXT             NOT NULL,
    price    DOUBLE PRECISION NOT NULL,
    strategy TEXT             NOT NULL,
    reason   TEXT             NOT NULL
);
CREATE INDEX IF NOT EXISTS ix_signals_symbol_time ON signals (symbol, time_ms);

-- =====================================================================
-- Raw market data — Timescale hypertable
-- =====================================================================

-- One row per trade tick from the Finnhub feed. This is the single source of
-- truth for market data; candles are derived from it.
CREATE TABLE IF NOT EXISTS trades (
    time   TIMESTAMPTZ      NOT NULL,
    symbol TEXT             NOT NULL,
    price  DOUBLE PRECISION NOT NULL,
    volume DOUBLE PRECISION NOT NULL DEFAULT 0
);

SELECT create_hypertable('trades', 'time', if_not_exists => TRUE);
CREATE INDEX IF NOT EXISTS ix_trades_symbol_time ON trades (symbol, time DESC);

-- =====================================================================
-- Candles — continuous aggregate over raw trades
-- =====================================================================

-- Canonical 1-minute OHLCV. Real-time aggregation is on by default, so SELECTs
-- against this view include the most recent (not-yet-materialized) trades too.
CREATE MATERIALIZED VIEW IF NOT EXISTS candles_1m
WITH (timescaledb.continuous) AS
SELECT
    time_bucket('1 minute', time) AS bucket,
    symbol,
    first(price, time) AS open,
    max(price)         AS high,
    min(price)         AS low,
    last(price, time)  AS close,
    sum(volume)        AS volume
FROM trades
GROUP BY bucket, symbol
WITH NO DATA;

-- Keep the materialized part fresh; recent minutes are filled in by real-time
-- aggregation between refreshes.
SELECT add_continuous_aggregate_policy('candles_1m',
    start_offset      => INTERVAL '3 hours',
    end_offset        => INTERVAL '1 minute',
    schedule_interval => INTERVAL '1 minute',
    if_not_exists     => TRUE);

-- ---------------------------------------------------------------------
-- Optional extras (uncomment to enable):
--
-- Coarser candles as a hierarchical continuous aggregate on top of candles_1m.
-- The frontend currently resamples 1m on the client, so this is not required.
--
-- CREATE MATERIALIZED VIEW IF NOT EXISTS candles_5m
-- WITH (timescaledb.continuous) AS
-- SELECT time_bucket('5 minutes', bucket) AS bucket, symbol,
--        first(open, bucket) AS open, max(high) AS high,
--        min(low) AS low, last(close, bucket) AS close, sum(volume) AS volume
-- FROM candles_1m GROUP BY 1, 2 WITH NO DATA;
--
-- Compress raw trades older than 7 days to save space while keeping them queryable:
-- ALTER TABLE trades SET (timescaledb.compress, timescaledb.compress_segmentby = 'symbol');
-- SELECT add_compression_policy('trades', INTERVAL '7 days');
