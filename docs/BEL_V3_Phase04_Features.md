# BEL V3 Phase 4 — Feature engineering and R02 dataset

2026-12-29 — **OFFLINE_VERIFIED / RESEARCH_ONLY / NO_TRADE**. R02 is a separate immutable research dataset, not a qualified model release. No training, threshold fitting, provider request, broker order, production activation, database migration or SQL write occurred.

## Release and provenance

- New dataset: [R02](D:/Personal/Project_tut/NiftyLightGBM_App/data/bel_v2/R02), raw source and replay snapshot: [sources/R02](D:/Personal/Project_tut/NiftyLightGBM_App/data/bel_v2/sources/R02).
- Source includes all 498,296 SQL records with original OHLCV, timestamp, completion, quality and session classifications. Strict Phase 2B validation selected 496,260 regular/special continuous candles from the five approved pairs. Auction candidates, legacy unknown-quality rows and unrelated NIFTY 1m were retained in the raw snapshot but excluded from replay inputs. No price-basis conversion or filled observations. Corporate-action status UNVERIFIED_RANGE (ledger through Dec 24) and provider price basis UNVERIFIED.
- SQL raw content SHA-256 (canonical ordered rows): `61e04d6c2250795143b4eddaf71afc92aa698c07e30058967f3931d0a83782a3`, matched before and after. 748 input file digests and 22 output file digests verified independently. R02 manifest SHA-256 `1a5f59d1fa15b12aa5c9e05861066d123c36300925fa5a089c4ebbd9fce52f98`. R01/R02 schema SHA-256 identical `af869604c5a59279ddabf0932aeccfbe92f39a7746be2de24b006871fba3efa9`. All 107 names, source groups, types, profile ordering and schema version BEL-FEATURES-1 identical. R02 output size 109,895,177 bytes; source stage 207,739,696 bytes.

Implementation uses the existing .NET `BelV2FeatureService`, `BelMovementService`, regime calculator and recovery/trap state machines directly through a read-only frozen snapshot repository in `tools/BelFeatureReplay`. No web host, inference service or background collection starts. `src/bel_v2/features/release02.py` reuses the R01 matrix, outcome definitions and train-only quality selection; `matrix.py` accepts the additional validated-source flag while retaining R01 behavior. The new array evaluation of event outcomes uses the same Phase 9/10 formulas and is checked against the existing functions. Code and runtime feature settings are hashed in the manifest. Replay and build logs are local.

The corrected .NET regime history now uses actual session windows, reports `SPLIT_WINDOW_REQUIRES_RESET` after the break, and never emits fictitious break minutes. The movement history uses the latest actual decision time for retrieval, exact full-day calendar grids for reference eligibility, and exact exchange-clock volume lookup instead of position offsets. The 14-day reference query starts at IST midnight to capture complete prior sessions even when opening times differ. `BelV2FeatureService` checks each actual completed minute against the calendar. `ObservationReport` coverage uses actual slots. Ordinary-session formulas and schema retained. The two 2024 DR split dates remain fully represented in raw inputs and eligible as complete previous-session references; their first 45-minute window is below the existing warmup and the second window is explicitly excluded from decision features to avoid bridging the break or redefining the opening range. A separate segmented feature contract would be needed to use that second window.

## Features and eligibility

742 represented dates, 275,485 scheduled BEL minute decisions, 237,950 valid decision rows across 739 dates, 37,535 unavailable/warmup rows. No valid decision rows on 2024-03-02, 2024-05-18 (split) or 2025-07-31 (first minute missing). All complete historical price records remain present in the raw snapshot. R02 records each decision clock and missing reason in metadata, and stores actual provider publication timestamps as null because historical availability is a candle-close proxy. Advanced fields remain null. No historical revision history or genuine prospective publication-delay evidence exists.

| Profile | Ordered schema columns | Eligible rows | Requirements |
|---|---:|---:|---|
| A | 48 | 237,950 | Valid completed technical feature core |
| B | 55 | 237,945 | A and contemporaneous NIFTY, BANKNIFTY and PSE, broad/sector/alignment. DEFENCE unavailable |
| C | 72 | 218,660 | B and present regime, movement, recovery and trap state features |

Optional mathematically undefined fields retain null without imputation, including close position on flat candles, prior-day reference when unavailable, and optional recovery evidence. All profile eligibility masks are stored separately from the exact ordered full schema in `eligibility.parquet`. Previous high/low present on 237,300 rows each, same-clock volume on 237,260, each required index on 237,945. 5 B/C exclusions from the single missing index-context start. 29 all-null columns: `vsDefence` and all 28 D/E order book, flow, liquidity, futures and options fields. No observed constant or 99%-dominant feature among the 78 remaining schema fields; descriptive pair report contains 86 numeric pairs with absolute Pearson correlation >=0.90. See `quality.csv`, `pairs.csv`, `coverage.csv` and `profile_coverage.csv`. The latter counts eligible rows per feature-bearing date; absent date/profile rows correspond to zero eligible rows and are reconciled by `sessions.csv`/metadata.

## Chronological labels and partitions

Existing direction target and 56 movement labels (percent 0.3%, prior ATR 2x; 1/3/5/10 minute close, excursion, first-passage and volatility expansion) saved in 57 ordered wide columns. Event IDs saved separately. Recovery/base/failure and trap failure/continuation at 3/5/10/15 minutes use frozen event context: 391,438 matured recovery episode/horizon rows, 113,440 matured trap event/horizon rows. Event tables are chronological within horizon. Trap overlap-purged sample flag preserved. Complete mature windows require actual same-session uninterrupted minute starts/ends; no across-gap or across-session labels. Event counts are grouped by distinct event, not repeated minute warnings. The 103 binary/class report targets have 227,712 populated session/profile/target rows and 1,236 partition/profile/target rows in the corresponding prevalence CSVs. Missing session/target groups indicate zero eligible samples. Mature label coverage and positive counts are available independently of feature eligibility.

Selected overall label prevalence (all usable decision rows; detailed counts by each profile and partition are in `prevalence_by_partition_profile.csv` and `prevalence_by_session_profile.csv`).

| Target | Eligible | Positive | Distinct positive events | Prevalence |
|---|---:|---:|---:|---:|
| DOWN 15m | 226,885 | 91,030 | 14,243 | 40.12% |
| SIDEWAYS 15m | 226,885 | 50,005 | 22,744 | 22.04% |
| UP 15m | 226,885 | 85,850 | 13,722 | 37.84% |
| Fall excursion 0.3%, 5m | 234,255 | 13,809 | 3,763 | 5.89% |
| Rise excursion 0.3%, 5m | 234,255 | 14,977 | 3,881 | 6.39% |
| ATR 2x volatility expansion 5m | 234,255 | 108,412 | 9,891 | 46.28% |
| Recovery 5m | 98,865 | 3,411 | 825 | 3.45% |
| Base 5m | 98,865 | 60,520 | 2,973 | 61.21% |
| Failed recovery 5m | 98,865 | 10,150 | 2,342 | 10.27% |
| Bull trap percent 5m | 6,871 | 685 | 685 | 9.97% |
| Bear trap percent 5m | 7,111 | 835 | 835 | 11.74% |

| Partition | A | B | C |
|---|---:|---:|---:|
| 2024–2025 development | 160,245 | 160,240 | 147,059 |
| 2026 Jan–Mar tuning | 19,500 | 19,500 | 17,832 |
| 2026 Apr–Jun calibration | 19,500 | 19,500 | 18,007 |
| 2026 Jul–Dec historical comparison | 38,705 | 38,705 | 35,762 |

Three expanding development walk-forward folds validate July–Dec 2024, Jan–Jun 2025 and July–Dec 2025, each with a complete intervening embargo session. The final development fit ends 2025-12-30 (Dec 31 embargo), and frozen development-only selection is applied to tuning, calibration and historical comparison. `folds.json` lists ordered retained/dropped fields, eligible train/validation counts and calendar bounds. Train-only preprocessing rules remove absent/constant/99% mode fields and subsequent numeric features with Pearson absolute >=0.95; no imputation or target-based selection. Final reference selection retains 34/39/56 A/B/C fields, respectively, without changing archived 107 fields. Mature windows already purge cross-session overlap; prior day embargo adds separation. July–Dec 2026 was previously inspected research data, so neither it nor repeat historical analysis qualifies as unseen prospective test evidence. Future sessions reserved for independent evaluation.

Drift: `drift.csv` reports test session means standardized by only the corresponding eligible training mean/std per fold and profile. Median absolute standardized mean over A fields and comparison dates is 0.250; strongest comparison shifts for C include previousLow (1.346) and absolute price/EMA fields (about 1.324). C fall excursion 0.3%/5m prevalence changes from 6.74% development (9,755/144,713, 2,704 events) to 1.73% historical comparison (608/35,171, 253 events); C recovery 5m from 4.01% development to 1.25% comparison. These are distribution changes, not accuracy measurements. All per-target counts retained. No threshold tuning or performance qualification.

## Verification

- Actual .NET historical replay of all 742 dates, 27 complete truncated-history checks across nine dates including split, shortened, missing-volume, index-gap and special-session dates. Every eligible row clock/order/missing-source contract validated; historical observation and availability equal the assumed candle completion, actual publication unknown. Independent Python parity for technical/5m/index features and preceding-session high/low and same-clock volume; max absolute difference `6.061e-12`. 1,003 sampled recovery/trap label comparisons against the original evaluation functions passed. Independently verified all non-null wide label horizons and both event-label maturity tables against the contiguous feature time axis and same session. Feature arrays, label index, manifest/inputs, Parquet round-trip and profile orders verified. Full feature matrix has 237,950 x 107; metadata 275,485 rows (237,950 VALID, 37,535 UNAVAILABLE); labels 237,950 x 57. No forecast on synthetic data or actual live verification claimed.
- Existing .NET `OrderedProfilesAndProxyParity` fixture verifies candle-derived historical/live proxy values and archived feature schema, with no advanced fields synthesized. Python synthetic archive fixture selected from the actual local test harness. Actual provider publication/receive-time parity still requires authorized future observations.
- .NET Release functional suite including read-only SQL compatibility 312 passed, 1 skipped, zero failed. Four existing performance-only benchmarks excluded; isolated writable paper journal rehearsal skipped. New split-grid test included. Replay Release build succeeded with 0 warnings/errors. Python targeted 32 passed, 1 optional fixture skipped; complete unit/integration suite with isolated fixtures **506 passed, 163 subtests passed**, zero failures. Angular source unchanged in Phase 4; no separate Angular build needed.
- Fresh SQL verification final counts: MarketCandles 498,296; MarketCollectionStatuses 6; MarketLiveCollectorStatuses 1; PredictionHistory 12; BelPaperSignals 0; migrations 6. Zero duplicate keys. Content hash before/after identical. Existing protected data 183 files (excluding new R02 and sources/R02) tree SHA-256 `81de3cbad2fec1be19b14200eaa32bc061a9b8984826caa5c42fe9acfd5562f4`, existing models 10,143 files `add7554528642833fd5e3232ca54a159a3d75c88e113ad3280376fc9ccabdb6c` both match the Phase 3B baseline, including R01, WF01R and CAL01.

### R02 deliverables

`features.parquet`, `labels.parquet`, `metadata.parquet`, `label_events.parquet`, `recovery.parquet`, `traps.parquet`, `eligibility.parquet`, `schema.json`, `manifest.json`, `manifest.sha256`, `folds.json`, `source-evidence.json`, `sessions.csv`, `gaps.csv`, `coverage.csv`, `quality.csv`, `pairs.csv`, `drift.csv`, `profile_coverage.csv`, `prevalence.csv`, `prevalence_by_session_profile.csv`, `prevalence_by_partition_profile.csv`, `leakage.json`, `event_label_parity.txt`. The manifest binds row source/replay files and code; no existing artifact overwritten. Build log `BEL_V3_Phase04_Build.log` records all completed stages.

**Phase 4 complete within research-only scope.** Any future training remains separately authorized. Price adjustment convention, actual historical publication timestamps, unavailable advanced observations and independent unseen evidence remain unresolved. No model qualification or live activation. NO_TRADE and RESEARCH_ONLY stay in force.
