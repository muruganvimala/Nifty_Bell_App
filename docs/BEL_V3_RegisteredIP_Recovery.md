# Registered-IP correction and authorized recovery — 2026-12-31

RESEARCH_ONLY / NO_TRADE. No orders, retraining, threshold changes or migrations.

## Configuration and diagnostic

Outbound IPv4 matched the operator-confirmed registered IP `157.51.121.27`. Python requests and .NET HttpClient checks both matched. Updated the existing API User Secret `MarketData:AngelOne:ClientPublicIp` and Python private `.env` key `ANGEL_CLIENT_PUBLIC_IP`. Programmatic comparisons confirmed all other User Secrets and `.env` values were preserved, including redirect configuration; no ngrok URL was changed.

Python previously depended on SDK IP autodetection. Added an optional Settings field and instance-level SDK override before login. The installed SDK's requestHeaders reads `clientPublicIp`; both that property and its `clientPublicIP` alias are set. An unset override preserves existing behavior, and invalid IPv4 is rejected before login without echoing its value. No SDK dependency or model was replaced. Python broker clients created subsequently load the new private setting; the four existing inference services were preserved because they are not broker collectors.

Executed the existing single-attempt read-only historical diagnostic exactly once: NIFTY FIVE_MINUTE, 2025-10-23 09:15–15:30 IST. Authentication and retrieval succeeded, 75/75 validated candles, zero parser rejections, no diagnostic SQL insertion. The client used maximumAttempts=1. Evidence: `tmp/sync-registered-ip-diagnostic.log`, `output/MarketDataSync/ip-configuration.json`; no secrets or tokens printed.

Reloaded only the owned Historical-mode API to refresh cached options. Live collectors and archive collection remained disabled; existing Python, Angular and scheduled-task configurations were preserved.

## Authorized resume and SQL validation

Resumed existing job `f8056f92919f49269fabc36c25e16909` once; no new collection job was created. Scope: December 31, BEL 1m/5m and NIFTY/BANKNIFTY/PSE 5m, 233 actionable candles. Existing checkpoints, raw-response archive, conservative shared limits and strict no-retry-on-403 sync behavior were used. No HTTP 403 occurred in this authorized run.

| Series | Inserted | Repaired | Final regular-session coverage | Failed requests |
|---|---:|---:|---:|---:|
| BEL 1m | 128 | 1 | 375/375 | 0 |
| BEL 5m | 26 | 0 | 75/75 | 0 |
| NIFTY 5m | 26 | 0 | 75/75 | 0 |
| BANKNIFTY 5m | 26 | 0 | 75/75 | 0 |
| PSE 5m | 26 | 0 | 75/75 | 0 |

Total: 232 inserted, one repaired, zero skipped duplicates, zero failed requests. At the first post-collection verification, SQL candle count was 500,019 → 500,251 and all 500,018 other original candle rows retained identical ordered row hashes. The original 09:44 BEL NULL-volume projection was preserved in repair provenance before genuine provider volume 7,946 and OHLC replaced the invalid projection. All 207 inspected protected artifact/data hashes remain unchanged; six existing migrations remain.

All selected series have zero missing slots, internally invalid OHLCV/quality records, duplicate groups or non-UTC timestamps. BEL minute starts span 09:15–15:29 IST; five-minute starts span 09:15–15:25 IST. **74/75** BEL five-minute OHLCV bars match minute aggregation. At 13:50 IST, minute-derived open/low are 401.30/401.15 while the historical five-minute bar reports 401.15/401.10; high 401.80, close 401.70 and volume 37,936 match. This involves a previously stored live minute at the collector shutdown boundary and newly recovered historical data. The existing internally valid minute was preserved; the exact discrepancy requires separately authorized authoritative one-minute reconciliation, not a silent overwrite. No extra provider request was made for that discrepancy. Auction data and original prospective observations were not altered.

## Retrospective research and evidence

The requested job finished **Completed**. Existing feature/indicator/regime/recovery/trap calculations generated 375 feature rows, 325 eligible rows, **3,421 actual target scores and 2,204 unavailable target results**. All fifteen frozen research targets produced actual scores on eligible inputs. Outputs are explicitly RETROSPECTIVE; these are not original live observations or prospective qualification evidence. Warm-up, invalid feature clocks, absent preceding declines and ineligible cohorts remain unavailable rather than being forced into predictions. Counts and state are recorded in `output/MarketDataSync/RegisteredIpRecovery/verification.json` and `final-job.json`.

During final verification a separate locally authorized Last7 job (`406e876f846848b98d139ead829a1dff`, December 25–31, 699 actionable slots) started after the requested job completed. It was not submitted or stopped by this recovery procedure. It repairs additional older invalid records, so later global counts/checksums are not isolated evidence for the 233-candle run. The original verified post-collection snapshot is retained as `verified-postcollection-before-other-sync.json`; the final inventory lists later jobs separately. The dashboard correctly prevents another concurrent start while that job runs. Today's read-only preview now reports zero missing/invalid slots.

Persistent progress: `RegisteredIpRecovery/progress.jsonl`. Immutable original/replacement provenance, consent and raw-response/checkpoint files remain under the existing per-job sync store. Model outputs are in versioned per-job `retrospective-predictions-*.jsonl` files. The running dashboard receives the existing sync-completion refresh event/polling update.

Tests: new public-IP/header behavior plus collection/rate-limit regression tests: 25 passed. Existing AngelClient login/read-only tests: 8 passed, 90 deselected, three subtests passed. No mocked test called SmartAPI. Actual provider diagnostic and authorized production recovery are reported separately above. No model, schema or dataset was modified.
