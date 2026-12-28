# BEL V2 · Prospective validation protocol

**DATA_COLLECTION_REQUIRED · MODEL_QUALIFICATION_PENDING · NO_TRADE.**
R01, WF01R, CAL01, the calibration plans and thresholds are frozen. The
previously inspected dates through 2026-12-28 are not prospective validation.
Do not refit, retune, replace models or lower thresholds using this sample.

Collect at least 30 genuinely unseen, separately approved regular sessions,
with sufficient distinct positive events and adequate data quality. Thirty
dates alone do not qualify a policy. Preserve the original feature and
decision archive, raw and calibrated probabilities, hashes, availability and
decision timestamps, abstentions, and subsequently matured outcomes. Preserve
additional later sessions separately for future experiments. Keep unavailable,
late, missing, duplicate and unauthorized data explicit.

The existing `Prospective` profile requests 11 class/target decisions across
direction, fall, rise, recovery, failure, base, bull/bear traps and volatility
expansion. It requires separately approved live depth and archive capture.
Its actual live coverage and timestamps have not yet been validated.

After a session has closed and the archive has drained, an operator can run
the existing evaluator from the Python project. Replace the date and paths
with the approved session and the same archive/report paths used at startup:

```powershell
Set-Location D:\Personal\Project_tut\NiftyLightGBM_App
$day = 'YYYY-MM-DD'
.\.venv\Scripts\python.exe -B -m src.bel_v2.prospective --verify
.\.venv\Scripts\python.exe -B -m src.bel_v2.prospective `
    --day $day --archive 'D:\MarketDataArchive' `
    --reports "$env:LOCALAPPDATA\NiftySystem\reports"
```

The evaluator rejects pre-freeze or unclosed dates, checks frozen plans and
model hashes, and writes under `CAL01-prospective`. It requires a single
consistent session and complete decision inventory; it currently marks a
session complete only with 375 distinct minute ends from 09:16 to 15:30 IST,
325 exact valid feature ends from 10:06 through 15:30 after 50 warm-up minutes,
and 4,125 unique decision records including abstentions. R01 complete dates
and a full synthetic session verified the expected grid. Real availability
remains untested. The [dated wrapper](BEL_V2_LiveObservation_Runbook.md)
automatically invokes the command after a clean close. The command can also
be run manually after checking archived evidence. Never reconstruct missed
predictions. Reject ambiguous restart partitions or changed daily records.

The first 30 complete, eligible post-freeze dates form the review set.
The review lists excluded dates and reserves later complete dates outside
its metrics. Supply only genuinely unseen, authorized days. A date after
the freeze is necessary but cannot prove independence. Preserve raw Parquet,
manifests, daily outcomes and report versions with access controls. Keep a
separate untouched cohort for future experiments. Do not open it to tune CAL01.

Frozen calls require GATE_PASS, the original cutoff, matching model hash,
version and horizon, and scoring within five seconds. These are retrospective
diagnostic calls. The actual decision stays NO_TRADE or UNAVAILABLE. Missing
scores count as abstentions in mature eligible windows. A mature outcome
requires contiguous future bars in the same session. Terminal direction uses
15 minutes, other selected definitions five. The evaluation reuses Phase 8–13
barriers, recovery episodes, purged ATR breaches, event grouping, cooldown
and 1,000 session bootstrap draws. Lead is minutes to the first qualifying
bar less scoring delay for excursion/range hits. This is a bar-end proxy.
Exact intrabar onset and lead for terminal-only targets are unavailable.
Results include regime and fully available advanced-source slices. Inspect
the number of represented sessions per slice before interpreting intervals.

Require at least 30 fresh complete sessions overall. Existing per-plan gates
include 15 represented sessions, 10 active dates, 50 calls, 30 distinct events,
20 detections, 20% minute and event recall, 1% coverage, at most one false
alert per session and both precision lower bounds clearing the proposed tier.
No prospective evidence has accrued in this run. Undefined estimates remain
unqualified. Rare targets need additional predeclared validation before review.

Review minute and distinct-event precision/recall, coverage, false
alerts/session, session-bootstrap confidence intervals, advance warning lead,
regime and data-availability slices. Distinguish event onset from outcome
maturity. Apply all existing [Phase 13 support and precision gates](BEL_V2_Phase13_Thresholds.md),
including event counts and both lower confidence bounds. Record insufficient
support as unqualified, not as success. Any qualification requires a separate
review and does not authorize trading.
