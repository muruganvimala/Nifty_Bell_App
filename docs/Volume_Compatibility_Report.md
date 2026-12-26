# Volume compatibility report

## Finding

**The current live V1 prediction path cannot provide a valid prediction from
the configured SmartAPI WebSocket candles.** No volume is fabricated or
substituted. The Python inference adapter returns `VolumeUnavailable` for a
null volume, while the live SmartAPI LTP collector stores null volume.

## Evidence

### Original training inputs

Read-only inspection of `D:\Personal\Project_tut\NiftyLightGBM_App\data\raw\nifty_5min.csv` found 36,769 rows from 2024-12-09 09:15 IST through
2026-12-04 15:25 IST. All 36,769 `volume` values are numeric zero; there are
no null, positive, or negative values. OHLC values are non-null and valid,
timestamps are sorted and unique.

The original 75-feature V1 builder requires an OHLCV frame and validates that
the `volume` column exists, but none of the ordered V1 features uses volume.
Zero volume is accepted. Thus the original training input contains a numeric
zero placeholder/representation, not measured positive index traded volume.
The source artifact does not establish why the provider emitted zero. The
training/inference interface matches only in column shape; the live null and
historical zeros do not have identical semantics.

### SmartAPI historical candles

Angel One documents historical candles as six-value rows
`[timestamp, open, high, low, close, volume]`; its own NIFTY index example
returns volume `0`. This confirms that a numeric zero is returned for an
index example, but does not make it a count of executed trades.
[Official historical candle documentation](https://smartapi.angelbroking.com/docs/Historical).

The .NET parser preserves the sixth field as nullable decimal. It does not
derive volume from another instrument. This audit did not call the provider
because no SmartAPI credentials were configured in the inspected environment
or appsettings.

Historical parser-created `MarketCandle` rows keep the entity's default
`DataQuality.Unknown`; the Python adapter rejects them before feature
calculation. This is a separate quality gate from volume and needs an
explicitly reviewed provenance mapping before historical SQL candles can be
used for inference.

### SmartAPI live ticks

The current subscription builder requests mode 1 (LTP). The packet parser
extracts token, timestamp, sequence, and price, then creates a `MarketTick`
with `IncrementalVolume=null`. The one-minute aggregator stores `Volume=null`,
and five-minute rollup sums volume only when all five minute values are
present; otherwise it remains null. No trade volume exists in the current
collector path.

Angel One's WebSocket documentation describes the current modes and exposes
`tradeVolume` in richer quote data. That documentation does not prove that an
index's field is a valid traded-volume series or that it matches the
training representation. Do not switch to FULL mode or map index zero without
separately verifying actual NIFTY 50 responses and field semantics.
[Official SmartAPI WebSocket 2.0 documentation](https://smartapi.angelbroking.com/docs/WebSocket2).

Futures or ETF volume would represent a different traded instrument and
cannot be substituted into the NIFTY index volume column without a separately
designed, evaluated model input contract. No such substitution was made.

## Recommendation

Keep the existing null-volume rejection. Historical zero and live missing are
not silently equated. Because V1 does not use volume in its 75 features, a
future separately reviewed adapter could establish an explicit provider
availability contract for the required column, but it must label the value's
meaning and demonstrate parity with training input. Until that work is
approved, do not call live V1 inference valid on these candles.
