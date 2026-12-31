# BEL V3 Phase 7A market microstructure readiness audit

2026-12-31 | READ_ONLY_AUDIT_COMPLETE | DATA_COLLECTION_REQUIRED | NO_TRADE

## Actual observation scope

Audit began at 07:00 IST before the 08:55 authorized observation startup. The existing task was Ready; no December 31 archive existed in the inspected tree. Only genuine December 30 live archives were available. Services and schedules were not altered. The report does not claim a running trading-session inspection or new live verification.

The original archive has 19 manifests, 326,978 physical rows, 13 completed datasets and six incomplete datasets. All 12,657 selected original Parquet parts for depth, order book, quotes, derivatives features and V2 feature vectors were checksum verified. Manifest hashes were unchanged before/after the scan. Empty OFI/liquidity/event manifests were inspected. Unselected diagnostic/decision/event parts were inventoried without claiming complete checksum coverage of all 19,803 parts.

## Implemented feature inventory

| Feature | Status | Actual implementation evidence | Remaining gap |
|---|---|---|---|
| OBI L1/L3/L5 and weighted OBI | IMPLEMENTED | backend/NiftyPrediction.Application/MarketDepth.cs:116?145; ArchiveMapping.cs:114?118 | Corrected live and prospective availability still pending |
| Microprice and deviation | IMPLEMENTED | MarketDepth.cs:136; bid + spread ? bid quantity/(bid+ask quantity); MarketDepth.cs:139 | Runtime/archive exists; no raw microprice slot in frozen 107 schema, deviation slot exists |
| OBI rolling change/slope | IMPLEMENTED | MarketDepthRollingWindow.cs:35?65, regression slope and last-minus-first | Dedicated second derivative/acceleration of depth imbalance is missing |
| OFI, normalization, rolling slope and acceleration | IMPLEMENTED | BelOrderFlowService.cs:42?86; OrderFlowStatistics.cs:98?161 | Zero original persisted OFI rows in available live session |
| Spread, percentage and expansion | IMPLEMENTED | MarketDepth.cs:122?139; MarketDepthRollingWindow.cs:62; OrderFlowStatistics.cs:147?150; LiquidityCalculator.cs:30 | Snapshot spread exists in schema; expansion delta/rate/ratio are absent from frozen model inputs |
| Bid/ask liquidity rates | PARTIAL | OrderFlowStatistics.cs:147?149 uses top-of-book quantity change per elapsed second | Dedicated five-level/windowed liquidity regression slope and schema slot missing |
| Depletion, disappearance and replenishment | IMPLEMENTED | LiquiditySide.cs:29?108 uses matched price levels, multi-level losses, refill quantity/rate/persistence | No original persisted liquidity rows |
| Absorption candidates and defence | IMPLEMENTED | LiquidityEvidence.cs:14?76 uses sustained opposing flow, stable price and repeated refills | Quote-derived candidates only; no participant identity, trade signing or proof of institutional activity |
| Futures basis, OI, positioning and acceleration | IMPLEMENTED | BelFuturesService.cs:5?62; Derivatives.cs:145?177 | Incomplete/stale spot and per-contract history; original live qualification missing |
| Options PCR, IV and Greeks contracts | PARTIAL | BelOptionsChainService.cs:25?61,65?138; Derivatives.cs:11,25?28 | Partial monitored chain only, no actual IV/Greeks observations; EnableGreeks=false |

OBI and microprice use visible five-level quote quantities. OFI uses changes between accepted snapshots. They do not identify exchange participants or classify actual aggressor-side trades. Existing sequence, stale, disconnect and loss protections remain intact. Top-of-book liquidity rate is distinct from a fitted multi-level liquidity slope, and OFI acceleration is distinct from OBI acceleration.

## Genuine archive coverage and missingness

| Dataset | Original rows | Observed minute buckets | Quality |
|---|---:|---:|---|
| bel_v2_features | 370 | 370 | {'UNAVAILABLE': 370} |
| futures_features | 58944 | 373 | {'VALID': 47882, 'PARTIAL': 5602, 'STALE': 5460} |
| futures_quotes | 27374 | 373 | {'VALID': 17480, 'PARTIAL': 9894} |
| market_depth | 10972 | 370 | {'VALID': 10972} |
| option_quotes | 20807 | 366 | {'PARTIAL': 11766, 'VALID': 9041} |
| options_features | 52164 | 368 | {'PARTIAL': 52148, 'VALID': 16} |
| order_book | 10972 | 370 | {'VALID': 10972} |
| order_flow | 0 | 0 | INCOMPLETE |
| liquidity | 0 | 0 | INCOMPLETE |
| events | 0 | 0 | INCOMPLETE |

There is one represented live date and zero fully accepted prospective microstructure training sessions. Minute-bucket presence counts only minutes containing at least one observation; it is not rolling-window continuity or a count of independent sessions. Derivatives observation buckets are not claimed as complete cash or NFO sessions.

All 10,972 order-book rows have non-null L1/L3/L5 OBI, weighted OBI, spread, microprice and microprice deviation (0% missing among accepted archived books). Rejected packets are excluded from this accepted-row denominator. Original diagnostic manifests record 7,089 invalid depth packets and the unsupported old sequence-gap resets; the exact packet-level rejection archive remains unavailable. Original flow/liquidity archives remain empty despite corrected calculation code. Retrospective corrected replay is not prospective evidence.

Cash depth covers 09:15:26?15:27:28 IST and 370/375 minute buckets (98.67%). Received interarrival median is 0.997 s, p95 5.954 s, maximum 141.932 s; 2,428 adjacent received intervals exceed the configured three-second continuity limit. These intervals cannot be silently treated as continuous. All 10,972 accepted books were available within three seconds of their exchange time, so snapshot freshness and temporal continuity give different results.

| Dataset | Exchange-to-receipt median ms | p95 ms | Maximum ms | Within 3 s |
|---|---:|---:|---:|---:|
| market_depth | 375.929 | 1089.235 | 1643.958 | 10972/10972 |
| order_book | 375.929 | 1089.235 | 1643.958 | 10972/10972 |
| futures_quotes | 307.692 | 936.377 | 2117.426 | 27374/27374 |
| option_quotes | 471.360 | 2007.822 | 4998.870 | 20136/20807 |

Timestamps were decoded as 100 ns ticks since Unix epoch, following ArchiveMapping.Stamp and archive_reader.frames. Derivatives feature envelope times are assigned processing/availability times and give zero envelope delay; those values are not evidence of fresh individual contracts. Per-contract freshness comes from stored Quality flags and quote clocks. Historical snapshots are stale relative to the current audit time.

Futures quote price/OI/traded volume are present in all 27,374 accepted quote rows. Options quote price/OI/traded volume are present in all 20,807 accepted quote rows. Presence does not imply full expiry coverage or a current trade. Of 58,944 futures feature rows, basis is non-null on 43,941 (74.55%), basis change on 32,229 and calendar spread on 14,043; 53,484 have a fresh current quote/OI flag. Remaining rows are stale/partial or missing required spot context.

All 52,164 options feature rows have PARTIAL_CHAIN_PCR coverage. PCR is non-null on 35,244 (67.56%). Across repeated chain snapshots, 299,198 of 1,147,608 leg slots have fresh quote/OI flags; these are repeated slots, not distinct instruments or independent events. ATM IV and Greeks have zero non-null observations. Complete-chain PCR, IV skew and Greeks are unavailable for advanced-model training.

All 370 original minute feature vectors have GAP_OR_INVALID_SESSION_PREFIX and Quality=UNAVAILABLE, with zero complete 107-value vectors. Therefore no microstructure-to-model decision-time training row was captured on this date. The failure is a candle/session-prefix rejection, not proof that every raw book value was missing.

## Frozen LightGBM inputs actually used

| Frozen plan | Horizon | Ordered inputs | Inputs with nonzero split importance | Advanced groups |
|---|---:|---:|---:|---|
| FALL_excursion_pct_5 | 5m | 39 | 31 | None |
| VOLATILITY_EXPANSION_range_atr_5 | 5m | 20 | 20 | None |
| base_3 | 3m | 20 | 20 | None |
| bull_Percent_3 | 3m | 34 | 34 | None |
| failure_5 | 5m | 30 | 22 | None |

Inspected verified joblib artifacts and their actual split importances. Inputs come from Minute, Completed5, Index5, Regime and/or Recovery groups. No frozen plan takes Book, Flow, Liquidity, Futures or Options inputs. Exact ordered names, model hashes, source groups and nonzero split features are in the machine-readable audit. Selected input names and nonzero learned split features are reported separately.

R02 has 237,950 rows on 739 eligible historical dates. Twenty-nine fields are entirely unavailable: vsDefence plus 28 Book/Flow/Liquidity/Futures/Options fields. Historical OHLCV availability cannot supply those missing observations. Existing MINUTE-R02-01 also uses C-profile technical/context inputs, not observed order-book or derivatives features.

## Candlestick and price-action inventory

| Detector or representation | Status and code | BEL V3 relevance |
|---|---|---|
| Candle body, upper/lower wick, close position, bullish/bearish flags, streaks | IMPLEMENTED: Python src/features/candle_features.py:10?35; BEL feature service and regime/movement inputs | Geometry is present in the 107 framework and selected frozen inputs |
| Inside bar, bullish/bearish engulfing | IMPLEMENTED: src/features/feature_builder_v2.py:259?270; session/contiguous-prior-bar gated | Existing Python pipeline; not dedicated binary fields in BEL 107 schema |
| Legacy engulfing helper | PARTIAL: src/features/candle_features.py:39?46 lacks explicit opposite-colour previous candle; helper does not itself enforce session boundaries | Reuse the session-aware V2 definitions for new research, preserve original model semantics |
| Long-wick/weak-close bull/bear traps, failed retests | IMPLEMENTED: BelPressure.cs:213?231 and BelBreakoutTrapService.cs:153?183 | Causal level/retest rules, not a generic pattern catalogue |
| Lower-wick exhaustion, higher lows, support retests, base/recovery | IMPLEMENTED: BelRecoveryDetectionService.cs:25?40,135?144 | Existing contextual recovery rules |
| Named doji, hammer, shooting-star, morning/evening-star and outside-bar detectors | MISSING in targeted production source search | Geometry is available, but named detector contracts/tests are absent |

## Separate 1m/3m/5m advanced-model readiness

All three horizons are DATA_COLLECTION_REQUIRED. Calculation infrastructure is substantially implemented, but available originals contain one impaired date, zero persisted OFI/liquidity rows, zero complete advanced feature vectors and no IV/Greeks. It is insufficient for chronological training/calibration, robust event-level validation or unseen-session qualification. Increasing horizon does not create missing microstructure history. Existing price-only models and NO_TRADE remain intact.

## Prioritized implementation plan for a separately approved phase

1. Validate corrected live ingestion and archival after the authorized session closes. Require per-symbol sequence semantics, rejected-packet reason categories, clock/queue/drop diagnostics, preserved last-valid snapshots with strict freshness, and original OFI/liquidity persistence. Inspect accepted cadence and genuine three-second discontinuities without lowering guards.
2. Fix point-in-time dataset readiness first. Record source observation/receipt/availability/decision clocks, per-feature freshness and missingness, incomplete candle reasons and context coverage. Build a separate versioned advanced schema/dataset from genuine observations. Keep raw observations and any corrected retrospective derivations separately identified; do not overwrite originals.
3. Extend existing calculators only where missing: explicit OBI second derivative with variable elapsed time; normalized multi-level bid/ask liquidity slopes across 5/15/30/60/180/300-second windows. Expose already computed microprice/spread-expansion/rates through the new feature/archive contract instead of duplicating collectors or changing frozen schemas. Test reconnect/gap, irregular cadence, zero depth, stale fields and truncated-history invariance.
4. Preserve partial-chain identity and per-contract freshness. Add coverage-aware futures/options features to the new schema only when independently observed. Keep full-chain PCR and IV/Greeks unavailable until provider support/authorization and complete valid observations exist. Never backfill these from OHLCV.
5. Reuse robust session-aware candlestick definitions in the advanced research pipeline. Add a small, precisely defined pattern set only if it contributes beyond existing continuous wick/body/close-position features. Test session boundaries, missing prior bars, zero ranges, split sessions and causal confirmation timing.
6. Collect multiple complete genuine sessions and sufficient distinct target events across regimes. Use existing 1/3/5-minute causal outcomes, session purging/embargo, explicit missing-feature profiles, event deduplication and matched technical-only baselines. Freeze prospective plans before independent evaluation. Existing 30+ unseen-session and event-support qualification criteria remain required. No training is authorized in Phase 7A.

## Audit evidence and integrity

Detailed counts, null counts, freshness, per-plan feature ordering/importance and before/after manifest hashes are in [BEL_V3_Phase07A_ArchiveAudit.json](BEL_V3_Phase07A_ArchiveAudit.json). Original archive manifests were unchanged. The audit only read production code, trusted frozen artifacts and Parquet data. No code changes, test runs, runtime changes, provider calls, training or orders occurred. The two audit documents and the permanent tracker are the only requested outputs. Existing live scheduling and NO_TRADE remain intact.
