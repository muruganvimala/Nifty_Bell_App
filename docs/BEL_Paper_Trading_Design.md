# BEL one-minute paper journal

Research only. No order interface, cash account, automatic execution, model edits or threshold updates. This is separate from the existing simulated portfolio.

## Capture and safety

The existing BEL collector persists a finalized BEL minute before requesting the existing continuous-session warning series. Only a warning corresponding to that exact new minute is submitted to the paper worker. Capture is opt-in. No REST reads, historical uploads or dashboard replays create positions. The collector submits to a process-local channel without waiting for model calls or journal SQL. The worker calls the existing BEL-EARLY-1M-V1 client for A and B sequentially with the same UTC cutoff. It retains nulls for unavailable outputs and never substitutes zero. Each model response must match the candle, training cutoff, rule score, version, hash format and quality contract. No experimental WF01 booster is used.

The calendar uses Asia/Kolkata, configured holidays and weekdays. Source bars start at 09:15 through 15:29 IST. A signal carries the completed bar's end, including the final 15:30 close. Warning warm-up requires at least 22 consecutive completed minutes and measured volume. Five-minute context and ML inputs have additional warm-up requirements. No warning event means no journal entry. Missing source bars invalidate the remaining VWAP prefix. The queue is not durable across a process crash. SQL transient failures receive three bounded retries with the same snapshot. Check coverage and application logs for gaps.

## Journal fields

BelPaperSignals has a GUID key, UTC signal and record times, symbol, model version, signal type, nullable entry time and price, status, reason, completion time, maximum excursions and a concurrency revision. An index enforces uniqueness on timestamp, symbol, version and signal type. The API derives timestampIst at +05:30, direction SHORT only for entries and probability from Target B. The immutable inputs JSON records price, raw fall classification, combined decision, fall and rise scores, both five-minute pressure scores, VWAP, EMA9/20, RSI, ATR, measured relative volume, index directions, quality, five-minute risk and both target probabilities, decisions and hashes. The three JSON marks include horizon, candle close time, actual evaluation time, price, fractional short return and excursions.

The primary signal type prioritizes SUDDEN_FALL_RISK, then STRONG_FALL_WARNING or EARLY_FALL_WARNING, otherwise UNAVAILABLE or NO_TRADE. Raw and combined classifications remain separate. A warning may have NO_TRADE status. Abstentions have no simulated entry or direction. They retain subsequent observations for recall.

## Opening and settlement

Require valid complete inputs, a combined SUDDEN_FALL_RISK, matching A and B risk decisions under their own qualified thresholds, a decision before the next minute completes and at least ten minutes remaining. Current V1 thresholds are both null. The expected result is observation only. Never interpret an unqualified score as a trade.

Entry is a hypothetical signal-close reference at T. RecordedUtc captures processing delay. This assumes a reference price, and does not demonstrate executable fills. Settlement uses only finalized BEL minutes starting at T or later and ending after T through the evaluation cutoff. It excludes the source candle and requires each intervening minute, valid quality, OHLC and volume. A 15-second sweep revisits persisted unfinished rows after restart. Missing minutes have 90 seconds of ingestion grace. Gaps, duplicates, incomplete bars and session boundaries stop evaluation. Open simulations then become EXPIRED. Existing marks are preserved. No overnight carry.

Short return = 1 - close / reference. Maximum adverse and favorable movement are respectively max(0, high / reference - 1) and max(0, 1 - low / reference) across the evaluated prefix. Marks use 3, 5 and 10 elapsed minutes. Only the ten-minute close determines WON (positive return) or LOST (flat or negative). No fees, spread or slippage are estimated. Notifications follow committed writes and carry the full journal row. Consumers can deduplicate by id and revision.
