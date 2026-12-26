# Experimental BEL one-minute early-fall models

## Protocol fixed before fitting

Two separate binary boosters use the same causal minute inputs. The public version is BEL-EARLY-1M-V1. Target A is the default. Each target has an independent artifact, hash, label and gate. Existing rule scores, five-minute BEL models, NIFTY V1 and their data are read-only. No order, migration, scheduled inference or database writes are part of this experiment.

- A is positive when the close three complete minutes later is strictly below the decision close multiplied by (1 minus the decline fraction). Default decline 0.003.
- B is positive when the minimum low of the next H completed minutes is at or below the decision close minus a multiple of ATR14 measured at decision time. H may be 3, 4 or 5 and defaults to 5. The default multiplier is 2. The window starts immediately after the decision candle. A touch counts.
- A and B have independent eligibility. Require every future BEL bar through the label horizon, in the same session. Future values are joined only to create retrospective labels. Neither target is an input.
- The local GET export reads stored data from July 1 through December 24, 2026. Rows are keyed by UTC bar start. Session open is 09:15 IST. Use the existing rule service's contiguous finalized minute prefix and measured whole-share volumes. Reject duplicate, invalid, incomplete or non-aligned inputs. No gap filling or volume imputation. Indicators reset each session.
- Reuse one-, three- and five-minute returns, VWAP distance and slope, EMA9/20, RSI, ATR, range expansion, prior support and resistance, relative volume and the five-minute selling-pressure score. Add signed body and upper/lower wick fractions of range, MACD(12,26,9), time since open and open-to-close returns of NIFTY, BANKNIFTY and PSE for the exact latest completed five-minute interval. A zero-range candle has zero body and wick lengths. No five-minute ML prediction is a feature. Require all context and a defined pressure score, so earliest possible decision is 11:05 IST. Historical simulation assumes zero feed delay.
- Regime is positive when at least two index returns are positive, negative when at least two are negative and mixed otherwise. Time segments use IST decision times before 12:00, 12:00–13:59 and 14:00 onward. These are ex-ante groupings.

## Evaluation and abstention

Split ordered usable trading dates, keeping all rows from a session together. Initial 50% for training, then expanding folds ending at 60%, 70% and 80%. Reserve the remaining dates for a single frozen-model test. Refit only the new experimental boosters through the 80% boundary. Never train on holdout dates. The holdout may overlap dates used in previous research and is not a prospective test. Unweighted binary log loss, fixed hyperparameters and no random resampling. Report class frequencies on each training block.

Compare the rule score ≥5, ML alone at each requested cutoff, and their conjunction. For precision-recall ranking use the continuous score, probability, or probability gated to zero for rule scores below five. PR-AUC is average precision. Warning coverage is warnings divided by eligible decisions. Undefined metrics stay blank. Thresholds 0.50 through 0.90 in steps of 0.10. The model gate is intentionally conservative. A combined threshold needs at least 10 alerts, 3 hits, precision ≥25% and ≥2 times prevalence, and recall ≥5% in **every** development validation block. Among qualifying thresholds maximize worst-fold F1, breaking ties toward higher cutoffs. The frozen candidate must pass those same minimums on the final holdout. A failed holdout cannot trigger a replacement search. The gate is a research screen, not a profit target.

Return NO_TRADE for no qualified threshold, low confidence, a negative rule decision or disagreement. A qualifying joint positive returns SUDDEN_FALL_RISK. An unavailable or invalid input is an HTTP error, never a dummy probability. Restrict retrospective API requests to dates after the artifact training cutoff. Never report a retrospective score as a contemporaneous stored forecast.

## Runtime and use

The .NET controller in nifty/Controllers/BelPredictionController.cs calls IBelMinuteModel through the scoped application dependencies in Program.cs. BelMinuteModel.cs in Infrastructure obtains the existing warning at the exact last completed minute, the minute session prefix and one aligned candle per index. No saved probability is used by the new feature list. The optional MLInference:BelMinuteBaseUrl defaults to http://127.0.0.1:8190/. The standalone FastAPI adapter checks each artifact hash and ordered schema against its manifest. This route does not require the existing Python adapters on 8000 or 8188. The existing Angular dashboard, rule engine and five-minute prediction routes are unchanged.

Start NseMcpApi on 5193 with live collection disabled as described in [the dashboard guide](Angular_Market_Dashboard_Report.md). In another terminal start the minute adapter.

~~~powershell
Set-Location D:\Personal\Project_tut\NiftyLightGBM_App
.\.venv\Scripts\python.exe -B -m uvicorn src.bel_early_api:app --host 127.0.0.1 --port 8190
~~~

Call the read-only research endpoint. Omit target for A, or use B for the ATR target.

~~~powershell
$url = 'http://127.0.0.1:5193/api/prediction/bel/early-warning/ml'
Invoke-RestMethod -Method Post -Uri $url -ContentType application/json -Body '{"symbol":"BEL","asOfUtc":"2026-12-24T08:30:00Z"}'
Invoke-RestMethod -Method Post -Uri $url -ContentType application/json -Body '{"symbol":"BEL","target":"B","asOfUtc":"2026-12-24T08:30:00Z"}'
~~~

The timestamp in the response is the UTC start of the minute that just completed. The rule score and selected threshold explain the decision. A null threshold prevents any risk alert. Use a cutoff after November 18, 2026. Invalid symbols or targets return 400, unavailable windows or in-sample dates return 422, an unavailable adapter or artifact returns 503 and an inference timeout returns 504.

## Reproducibility

The Python project contains src/bel_early_data.py (GET-only export), src/bel_early.py (shared feature extraction and targets), src/train_bel_early.py (training and evaluation), src/bel_early_api.py (inference) and integration_tests/test_bel_early.py. The dedicated directory models/bel_early_1m_v1 contains A.txt, B.txt, manifest.json, features.csv.gz, forward_predictions.csv, folds.csv and groups.csv. No other model folder is a training destination. The source hash in the manifest identifies the exact compressed export, including its gzip header.

For an independent experiment only, use fresh output paths. Neither script overwrites its existing output. These example commands are not part of application startup.

~~~powershell
Set-Location D:\Personal\Project_tut\NiftyLightGBM_App
.\.venv\Scripts\python.exe -B -m src.bel_early_data .\reports\minute-research.jsonl.gz
.\.venv\Scripts\python.exe -B -m src.train_bel_early .\reports\minute-research.jsonl.gz --decline 0.003 --horizon 5 --multiple 2 --output .\reports\minute-research-v2
~~~

The LightGBM parameters are 80 rounds, learning rate 0.045, 10 leaves, minimum 80 examples per leaf, L2 penalty 3 and seed 29. The only model inputs are the 24 named columns in the manifest. The display and labels use separate columns. MACD is EMA12 minus EMA26, with EMA9 signal and a histogram. The minute count is elapsed at completion. The rule score is used for comparison and the decision gate, not as a learned feature. See [evaluation](BEL_Early_1M_Model_Evaluation.md).
