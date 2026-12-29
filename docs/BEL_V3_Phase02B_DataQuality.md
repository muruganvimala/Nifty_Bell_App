# BEL V3 Phase 2B – Historical data quality

Updated 2026-12-29. All findings use completed historical SQL records and the Phase 2A shared NSE calendar. Research decision remains NO_TRADE / RESEARCH_ONLY.

## Implementation

| File (Python-project relative) | Purpose |
|---|---|
| src/historical_data_quality.py | Reusable candle validation, session classification, per-date slot coverage, duplicate/invalid rejection, exact OHLCV reconciliation, index-context alignment, research eligibility and read-only recovery plan. |
| src/corporate_action_quality.py | Versioned corporate-action ledger validation, reviewed-date checks, explicit raw/adjusted/unknown input basis and rational split/bonus price factor. |
| src/bel_corporate_actions.json | BEL corporate-action evidence, dividend dates, prior bonus and three official daily-reference comparisons. |
| src/nse_sessions.py | Reuse Phase 2A schedule classifications and auction boundaries. |
| tests/test_historical_data_quality.py | Boundary, missing, duplicate, timestamp, completion, OHLC, volume, special session, cross-interval, context and adjustment-factor tests. |

The validator uses an immutable input record and calculates session and quality status separately. A valid slot requires an aligned UTC timestamp, known symbol/interval, positive consistent OHLC, finalized data with accepted quality, and appropriate volume semantics. A duplicate or invalid occupied slot is a review item, separate from an absent slot. A continuous equity zero-volume slot requires review. Index null/zero volume means volume unavailable. Auction candidates are excluded from continuous grids and feature eligibility. No correction or synthetic filling is performed. Report statuses are advisory; the existing collectors and serving model paths are unchanged.

### Run the report

From the Python project root using the existing Windows-integrated SQL connection setting (set `SQL_CONNECTION_STRING` in the current process using the configured connection if needed):

```powershell
.\.venv\Scripts\python.exe -B -m src.historical_data_quality --from-date 2026-07-01 --to-date 2026-12-24 --nifty-minute-from 2026-12-18 --summary
```

Remove `--summary` for the per-session JSON, gap ranges and review reasons for all symbols. The CLI sends a fixed SELECT via a read-only connection and prints JSON. It has no recovery execution mode. Explicit scopes distinguish the shorter NIFTY one-minute collection period from missing slots. The report covers actual SQL records, and identifies records outside the requested scopes separately. A future calendar date with unknown schedule has no inferred expected slots.

## SQL classification

All 82,228 records were read. Of these, 82,067 satisfy the regular continuous price-session classification, 157 are BEL auction candidates (85 one-minute and 72 five-minute), and 4 NIFTY five-minute records are outside session at 15:35 IST with Unknown quality. Invalid timestamps, invalid OHLC, negative/fractional equity volume, incomplete records and duplicate keys each have count zero. The four Unknown-quality rows fail training validation. Auction candidates remain separate from invalid structural records. No special-session bars are stored. There are 53,148 measured positive BEL-volume records, 129 zero-volume BEL auction candidates and 28,951 index records with zero volume. All 53,120 continuous BEL rows have positive measured volume.

| Symbol/interval | SQL rows | Observed sessions | Continuous expected on observed dates | Valid continuous | Observed-date missing | Complete observed sessions |
|---|---:|---:|---:|---:|---:|---:|
| BEL 1m | 44,310 | 122 | 44,475 | 44,225 | 250 | 121 |
| BEL 5m | 8,967 | 122 | 8,895 | 8,895 | 0 | 122 |
| NIFTY 1m | 1,875 | 5 | 1,875 | 1,875 | 0 | 5 |
| NIFTY 5m | 8,994 | 122 | 9,150 | 8,990 | 160* | 37 |
| BANKNIFTY 5m | 8,987 | 122 | 9,150 | 8,987 | 163* | 37 |
| PSE 5m | 9,095 | 122 | 9,150 | 9,095 | 55* | 78 |
| DEFENCE 5m | 0 | 0 | 0 | 0 | N/A | 0 |

* Index envelope slots are nominal, since actual publication semantics are unverified. No automatic recovery is recommended. The complete scheduled audit range has 123 sessions including the uncollected 8 November special session. For BEL, total scheduled slots are 44,530 one-minute and 8,906 five-minute; missing scheduled slots are 305 and 11. For each five-minute index the nominal total is 9,164 (14 additional Muhurat slots). DEFENCE has no stored population.

### Cross-interval and context

8,895 observed-date regular BEL five-minute buckets were checked. 8,845 have five complete minute inputs and match stored five-minute open, high, low, close and volume exactly. The other 50 are July 1 morning. Including November 8, 61 buckets are uncomparable (50 July 1 and 11 November 8), including 11 missing five-minute bars. Zero comparable-bucket mismatches; max absolute difference in all five fields is zero.

Each of NIFTY, BANKNIFTY and PSE has a valid contemporaneous five-minute observation at **all 8,895 valid BEL five-minute starts**. DEFENCE has 0/8,895. Observed-date nominal gaps concentrate near the August–December CAS1 cash close: NIFTY 75 at 15:15 and 85 at 15:20; BANKNIFTY 77 at 15:15, 85 at 15:20 and one at 15:25; PSE 8 at 15:15, 44 at 15:20 and 3 at 15:25. These gaps do not affect the exact five-minute BEL context alignment in the current stored population. Index volume stays unavailable with the existing V1 convention preserved.

121 BEL sessions qualify as intraday price candidates using both intervals. July 1 five-minute coverage is complete, but its interval concordance lacks the missing minute prefix. July 1 minute session and November 8 session are rejected for whole-session training. Release-level qualification remains pending provider price-basis verification and separately authorized dataset construction.

## Corporate-action verification

Proposed three-year window: 2023-12-25 through 2026-12-24 inclusive, anchored to the last stored trading date. The [NSE BEL corporate-action register](https://www.nseindia.in/companies-listing/corporate-filings-actions?symbol=BEL) lists seven cash-dividend ex-dates during this window and no split or bonus. Annual reports confirm face value INR 1 and unchanged share capital over the reviewed recent financial years ([FY2023-24](https://nsearchives.nseindia.com/corporate/BEL_05082024190923_SignedNSE.pdf), [FY2024-25](https://nsearchives.nseindia.in/annual_reports/AR_27292_BEL_2024_2025_A_05082025205207.pdf), [FY2025-26](https://nsearchives.nseindia.com/corporate/BEL_05082026203450_Lettersigned.pdf)). A 2:1 bonus occurred ex-date 2022-09-15; old-share to new-share ratio is 1:3 for capital-price adjustment. It falls outside the window ([NSE FAOP53683](https://archives.nseindia.com/content/circulars/FAOP53683.pdf)).

| Ex-date | Cash dividend (INR/share) |
|---|---:|
| 2024-02-09 | 0.70 |
| 2024-03-22 | 0.70 |
| 2024-08-14 | 0.80 |
| 2025-03-11 | 1.50 |
| 2025-08-14 | 0.90 |
| 2026-03-06 | 1.95 |
| 2026-08-13 | 0.55 |

The adjustment ledger release is BEL-CA-20261229-v1. A factor is calculated only for an independently verified raw input with documented evidence, within reviewed dates, using exact share ratios and an explicit basis date. Unknown and already-adjusted inputs are rejected. Cash dividends require a separately verified total-return method and price reference. No dividend factor is invented; raw OHLCV is preserved. Within the reviewed dates there is no discovered capital action requiring a split/bonus factor. The historical provider convention remains globally UNVERIFIED.

### Independent public exchange-reference checks

Three official NSE CM daily archives were read in memory and compared to SQL using 5m regular-session aggregation. These are official public references, without authenticated SmartAPI requests, and no candles were inserted.

| Date | NSE O/H/L | SQL continuous O/H/L | NSE close / last trade | SQL continuous last | SQL auction-candidate close |
|---|---|---|---|---:|---:|
| 2026-07-01 | 413.00 / 417.65 / 411.40 | exact | 416.25 / 416.30 | 416.30 | — |
| 2026-08-12 | 406.00 / 406.25 / 399.30 | exact | 405.70 / 405.70 | 404.30 | 405.70 |
| 2026-08-13 dividend ex-date | 405.70 / 412.00 / 402.90 | exact | 410.50 / 410.50 | 409.35 | 410.50 |

Official files: [July 1](https://nsearchives.nseindia.com/content/cm/BhavCopy_NSE_CM_0_0_0_20260701_F_0000.csv.zip), [August 12](https://nsearchives.nseindia.com/content/cm/BhavCopy_NSE_CM_0_0_0_20260812_F_0000.csv.zip), [August 13](https://nsearchives.nseindia.com/content/cm/BhavCopy_NSE_CM_0_0_0_20260813_F_0000.csv.zip). All three OHL matches support the sampled stored price scale being consistent with exchange raw prices, including on both sides of the dividend. Official daily closes can differ from continuous last-trade prices. On the two August dates, late candidate closes equal official final closes.

| Date | NSE daily trade volume | SQL continuous | SQL late | Difference after including late |
|---|---:|---:|---:|---:|
| July 1 | 8,844,076 | 8,788,043 | 0 | 56,033 |
| August 12 | 13,125,672 | 12,699,744 | 346,363 | 79,565 |
| August 13 | 13,819,369 | 13,535,468 | 234,970 | 48,931 |

Daily volume covers a broader reporting population. These differences do not establish missing continuous candles or an adjustment factor. The previous isolated provider sample (Dec 24) exactly matched SQL; that evidence and these exchange references establish sampled price consistency but not a global SmartAPI split/dividend/volume adjustment convention. [SmartAPI historical documentation](https://smartapi.angelone.in/docs/Instruments) describes OHLCV without a general corporate-action adjustment guarantee. [Provider forum example](https://smartapi.angelone.in/smartapi/forum/topic/4744/update-needed-for-historical-stock-prices-after-split) reports historical split discontinuities. Actual BEL pre-bonus provider observations and authoritative comparison for all dates are unavailable. Preserve as-received and adjusted price basis distinctions in later data releases.

## Recovery plan (read-only)

| Date | Interval | Missing | IST start range | Evidence | Planning decision |
|---|---|---:|---|---|---|
| 2026-07-01 | 1m | 250 | 09:15–13:24 inclusive | 125 rows start at 13:25, all 75 five-minute slots exist; NSE daily file confirms trading | Confirm provider availability; collect only confirmed absent starts in an authorized future phase |
| 2026-11-08 | 1m | 55 | 14:20–15:14 inclusive | Special calendar and public NSE daily BEL record; zero SQL observations | Investigate provider special-session support |
| 2026-11-08 | 5m | 11 | 14:20–15:10 inclusive | Same | Investigate provider special-session support |

The [November 8 daily NSE archive](https://nsearchives.nseindia.com/content/cm/BhavCopy_NSE_CM_0_0_0_20261108_F_0000.csv.zip) contains BEL EQ with O/H/L/C 400.00 / 400.45 / 396.70 / 397.70 and 2,910,989 shares of daily volume. Trades occurred, so this is a missing SQL session with confirmed exchange activity. The archive does not prove intraday API retention or every individual minute slot. July 1 collector status is unavailable; existing two collection-status rows concern NIFTY. A truncated initial import is plausible but unverified. No recovery of the 157 auction candidate rows is indicated.

For three-year expansion, dates preceding December 2024 have no Phase 2A verified schedule and need calendar coverage before counting gaps. No additional history or intraday provider requests were made.

## Phase 2C readiness

Reusable validation and the read-only candidate/recovery population are ready. Resolve the three listed gap ranges, corporate-action provider convention and early calendar coverage where needed before a new dataset is qualified. Existing model and dataset files remain frozen.


## Verification and protected contents

| Check | Result |
|---|---|
| Targeted calendar and data-quality tests | 23 passed |
| Complete Python unit and integration suites | 501 passed, 163 subtests passed, 0 failed (existing synthetic archive fixtures selected) |
| .NET Release functional suite including read-only SQL compatibility | 290 passed, 0 failed, 1 skipped |
| Read-only report CLI against real SQL | Passed, valid JSON, 82,228 rows and three BEL recovery-plan entries |

The first complete Python run had a mismatched synthetic archive fixture selected by directory names alone. Selecting a fixture with verified snapshot alignment resolved that harness failure; the repeated entire run passed. .NET functional suite compiled Release and excluded the four existing performance-only benchmark groups, as in Phase 2A. The optional isolated paper journal write rehearsal was skipped. Angular source was untouched in this phase and its suite was not repeated.

| SQL table | Before | After |
|---|---:|---:|
| MarketCandles | 82,228 | 82,228 |
| MarketCollectionStatuses | 2 | 2 |
| MarketLiveCollectorStatuses | 1 | 1 |
| PredictionHistory | 12 | 12 |
| BelPaperSignals | 0 | 0 |
| __EFMigrationsHistory | 6 | 6 |

Sorted path + per-file SHA-256 tree hashes before and after were identical.
- Data (183 files): 81de3cbad2fec1be19b14200eaa32bc061a9b8984826caa5c42fe9acfd5562f4.
- Models (10,143 files): add7554528642833fd5e3232ca54a159a3d75c88e113ad3280376fc9ccabdb6c.
- New corporate-action ledger SHA-256: 23265cd6b7c0244d5a7a351371f532f452a26aadcad01539b8790ead1f4b2e7c.

Protected R01, WF01R and CAL01 match the pre-live audit and Phase 2A. No SQL updates, migrations, live collection, authenticated provider calls, backfill, model training or activation occurred.
