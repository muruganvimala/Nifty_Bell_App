# BEL-TIMESFM-R01 zero-shot research experiment

2026-12-31 | OFFLINE_VERIFIED | RESEARCH_ONLY | NO_TRADE

## Official model and isolated runtime

Official source https://github.com/google-research/timesfm, pinned commit ea457bd17a31c7df4d392ceef30bcb170ae1272a. Official checkpoint google/timesfm-3.0-pytorch, revision 297aa8f81ab7e152fa70c00de64e2da596d50572. Downloaded model.safetensors SHA-256 a7592b0a8432baee54483254e5647856911ce69e09d09a9bb65904b2d98f17da. The checkpoint contains roughly 330M parameters, 20 layers and nine quantiles (0.1?0.9).

The source is Apache-2.0. TimesFM 3.0 weights use the separate non-commercial, non-production license: https://huggingface.co/google/timesfm-3.0-pytorch. This isolated private study retains that restriction. It cannot be activated for production trading.

Official package requires Python >=3.10 and PyTorch >=2.0 for its torch backend. The separate `.venv-timesfm` uses Python 3.12, timesfm 3.0.2 and CPU torch 2.16.0+cpu. Exact packages are in research/bel_timesfm/environment.lock.txt. Original .venv and FastAPI dependencies were not installed into or changed. The official repository system checker passed; it describes the older 2.5 memory profile, so actual 3.0 CPU memory was measured separately. Hardware has 16 GB RAM and Intel UHD graphics. Inference used two CPU threads, one sample per batch, no training, no compiler tuning and no GPU.

## Data and causal protocol

Verified three-year R02 raw SQL snapshot contains 498,296 original records. Deterministic preselection chose four complete sessions per year from 2024?2026, 12 sessions total, at 13:00 and 14:30 IST. This is a bounded zero-shot pilot over the existing three-year source, not a replay of every session. All 8,079 OHLCV rows for selected dates in the source snapshot exactly matched actual read-only SQL queries, within 1e-7 numeric tolerance. No candles were collected or written.

Each of 24 anchors uses 128 consecutive completed BEL minute closes and an independently held 15-minute future window. No window crosses a missing minute, regular-session boundary or auction. Intraday windows retain raw provider prices and corporate-action uncertainty. Historical publication availability uses the existing completed-close proxy; genuine provider publication clocks are unavailable.

- Price mode forecasts BEL closes directly.
- Returns mode forecasts the prior 127 one-minute log returns and compounds only point forecasts into future prices.
- Multivariate mode jointly forecasts BEL and the last completed NIFTY/BANKNIFTY/PSE five-minute closes. Index carry is limited to the actual known close within four minutes. Past-only RSI, ATR and relative volume come from the existing causal feature pipeline. No future covariates are supplied.
- Genuine OBI, OFI, liquidity and derivatives history is absent from this study and is never reconstructed.

All modes forecast a 15-step path once and evaluate steps 1,3,5,10,15. No supervised fitting, calibration fitting, threshold selection or tuning occurred. The previously inspected sessions remain research evidence. TimesFM pretraining overlap with BEL cannot be independently established from its public model card.

## Actual forecast metrics

MAE/RMSE are rupee price errors on identical 24 anchors. Directional accuracy uses strict terminal price-change sign. Return quantile coverage is the marginal one-minute log-return coverage at that future step, while other modes measure native price coverage. Return quantiles cannot be summed into a valid cumulative-price interval. The stated nominal central interval is 80%.

| Inputs | Horizon | MAE | RMSE | Direction accuracy | Native 80% coverage | Persistence MAE | Drift MAE | Median ms |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| multivariate | 1m | 0.1265 | 0.1536 | 41.7% | 62.5% | 0.1208 | 0.1533 | 375.6 |
| multivariate | 3m | 0.2141 | 0.3153 | 45.8% | 79.2% | 0.1917 | 0.3425 | 375.6 |
| multivariate | 5m | 0.2659 | 0.3429 | 29.2% | 66.7% | 0.2333 | 0.4667 | 375.6 |
| multivariate | 10m | 0.3674 | 0.4426 | 41.7% | 79.2% | 0.3063 | 0.8146 | 375.6 |
| multivariate | 15m | 0.3907 | 0.5088 | 45.8% | 83.3% | 0.3708 | 1.1333 | 375.6 |
| price | 1m | 0.1260 | 0.1603 | 33.3% | 75.0% | 0.1208 | 0.1533 | 171.2 |
| price | 3m | 0.2287 | 0.3802 | 45.8% | 70.8% | 0.1917 | 0.3425 | 171.2 |
| price | 5m | 0.3044 | 0.4408 | 37.5% | 66.7% | 0.2333 | 0.4667 | 171.2 |
| price | 10m | 0.4411 | 0.6442 | 33.3% | 62.5% | 0.3063 | 0.8146 | 171.2 |
| price | 15m | 0.4883 | 0.7566 | 50.0% | 70.8% | 0.3708 | 1.1333 | 171.2 |
| returns | 1m | 0.1248 | 0.1569 | 37.5% | 75.0% | 0.1208 | 0.1533 | 176.1 |
| returns | 3m | 0.2390 | 0.4019 | 33.3% | 83.3% | 0.1917 | 0.3425 | 176.1 |
| returns | 5m | 0.3232 | 0.4769 | 33.3% | 70.8% | 0.2333 | 0.4667 | 176.1 |
| returns | 10m | 0.4271 | 0.7221 | 50.0% | 79.2% | 0.3063 | 0.8146 | 176.1 |
| returns | 15m | 0.5258 | 0.9384 | 41.7% | 83.3% | 0.3708 | 1.1333 | 176.1 |

Peak Windows process working set was 2.72 GiB. Timing is full 15-step inference for each mode, excluding initial checkpoint load, SQL extraction and browser transport. Detailed per-anchor predictions, quantiles, latency and baseline errors are in research/bel_timesfm/R01/.

Every TimesFM variant has higher MAE than persistence at every tested horizon. The 24-point population is small and does not establish reliable direction or quantile calibration. No model qualifies for activation or paper-trading promotion from these results.

## Matched LightGBM comparison

Existing frozen development-through-2025 direction classifiers were evaluated only on the eight eligible 2026 anchors. Their outputs are direction classes, so no artificial price MAE/RMSE was assigned to them. Comparisons use the same +/-0.05% three-class band. The 1m comparison is 100% for all models on eight SIDEWAYS examples, which provides no evidence of movement discrimination. At 15m, LightGBM class accuracy was 12.5%; TimesFM price/returns/multivariate achieved 25.0%/37.5%/12.5%. Eight anchors are insufficient to infer superiority. Original model weights were reused unchanged. Exact references and hashes are saved in lightgbm-baseline.json and lightgbm-comparison.json.

## Event risk and isolated visualization

Event risk remains null with NO_VALIDATED_PROBABILITY_ESTIMATOR. Native quantile coverage alone does not establish event probability calibration. A separate future study would need independent observed events, chronological probability estimation and untouched validation before exposing such risk.

After actual offline verification, added the independent FastAPI app `research.bel_timesfm.api:app` on loopback 8196. GET /api/bel/timesfm/samples lists verified anchors. GET /api/bel/timesfm/forecast?asOfUtc=...&mode=price&horizon=15 returns previously computed genuine forecasts, model hash, input timestamp, latency, native quantile space and research-only status. It serves an explicitly labelled OFFLINE_VERIFIED_CACHE, with no arbitrary live forecasting or provider calls. Unsupported anchors return UNAVAILABLE.

Angular /bel-timesfm (Forecast Research navigation) visualizes the last 32 observed closes, point forecast and price quantile band. Select 1/3/5/10/15 minutes, historical anchor, and input mode. Return mode withholds a cumulative price band and explains the missing interval. Model hash, timing and unavailable event probability are displayed. The 8196 service is deliberately absent from the production launcher and scheduled task. If it is stopped, the page reports that the isolated research service is unavailable.

[Price dashboard screenshot](../output/BEL_TIMESFM_R01/dashboard-timesfm.png) and [return dashboard screenshot](../output/BEL_TIMESFM_R01/dashboard-timesfm-returns.png) were captured from actual loopback API responses.

## Commands and verification

From D:\Personal\Project_tut\NiftyLightGBM_App, use the isolated interpreter. No existing Python environment activation is needed.

```powershell
.\.venv-timesfm\Scripts\python.exe -m uvicorn research.bel_timesfm.api:app --host 127.0.0.1 --port 8196 --no-access-log
.\.venv-timesfm\Scripts\python.exe -m pytest -q research/bel_timesfm/test_research.py
```

The existing Angular launcher/proxy routes only /api/bel/timesfm to this independent service. The ordinary scheduled observer remains separate. Initial installation used CPU torch from https://download.pytorch.org/whl/cpu and installed the pinned official local checkout into .venv-timesfm. Downloads and installation logs are in tmp/timesfm-*.log.

Python isolated tests: 3 passed. Angular: 47 passed, production build passed. Actual browser verified historical price and return views. Source scripts include prepare.py, evaluate.py, api.py and test_research.py, with versioned samples, raw forecast results, metrics, model provenance, manifest and SQL verification evidence. Dataset, existing model and SQL integrity checks are recorded in research/bel_timesfm/integrity.json.

Existing SEL five-model thresholds and MINUTE-R02-01 are preserved. No broker orders, authenticated market-data requests, migrations, dataset replacement or live activation. The authorized December 31 08:55 task was read back unchanged. New research API and temporary Angular processes are stopped after verification. NO_TRADE / RESEARCH_ONLY remains the final qualification status.
