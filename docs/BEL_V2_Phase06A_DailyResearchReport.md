# Phase 6A · Daily observation report

LiveObservation produces one timestamped JSON per orderly run under %LOCALAPPDATA%\NiftySystem\reports or the absolute -Reports directory. Names include the trading date, UTC creation time and a unique suffix. The application writes a temporary file then renames it. A manual stop produces an interim report. Multiple runs on the same date remain separate. The service requests shutdown after 15:32 IST and generates its report after the collector and archive workers have stopped. A process kill, OS outage or denied output path can prevent generation. Check the file and writer status before using the data.

System records the regular session boundaries, actual host start, component clocks, session coverage, depth and OBI snapshots, OFI, liquidity events, NFO packet and OI/IV counts, reconnections, drops, disk and process metrics. ArchiveSession contains the current writer's per-dataset manifests, row and file counts, status and gaps. Storage includes physical file bytes, daily growth and overall compression. SQL session coverage includes all matching stored rows for the date, even if already present before this run. PartialSession also checks actual startup and stop. SQL failures are never interpreted as successful zero prediction counts. Inspect SqlComplete and ManifestsAvailable first.

Predictions count persisted inference rows and available A/B probabilities. Observations count paper journal rows including abstentions. NoTrade counts abstaining journal records. Five-minute pairs retain independent model versions in PredictionHistory. A/B hashes, predictions and probabilities remain in BelPaperSignals.Inputs. ModelCoverage groups SQL history rows by version. NIFTY is counted separately by model version. The outcome table evaluates BEL.

| Horizon | Definition |
|---|---|
| 3 min | A, third following minute closes strictly below reference × 0.997 |
| 5 min | B, minimum low in following five minutes reaches reference minus twice observed ATR |
| 10 min | Descriptive rule warning, tenth following close declines strictly more than 0.3%. No trained ten-minute model is assumed. |
| 15 min | Existing five-minute BEL risk uses three subsequent lows and a 0.3% fall. Direction uses third subsequent close with a ±0.05% sideways band. |

Thresholds mirror the inspected manifest targets, evaluation.json chosen values and src/bel_train.py. Revalidate if those inputs change. ObservationReport joins each source close with exactly one completed valid bar per required slot. It excludes gaps, duplicate bars, overnight windows, future labels, missing model outputs and decisions recorded one minute or more after cutoff. This retrospective evaluation never feeds features back into inference.

CorrectWarnings, FalseWarnings and MissedWindows are window counts. Direction warnings mean DOWN, while CorrectClass also distinguishes SIDEWAYS from UP. A/B require the actual SUDDEN_FALL_RISK class. NO_TRADE contributes no positive warning. DistinctMovements groups by first qualifying candle completion within each target, rather than counting every overlapping window as a unique event. MissedMovements counts groups with no warning. AverageLeadMinutes uses the earliest actual recorded warning per correctly detected group through the qualifying candle close, not the unknown intrabar crossing time. This is conditional on eligible observations. Missing data, cold starts and discarded decisions limit coverage. These are observational labels, not executable fills or profitability.
