# BEL statistical regime experiments | R01

The Python package src/bel_v2/regime consumes the historical .NET baseline. Three expanding folds train on the first 60, 80 and 100 observed sessions and score the next 20, 20 and 22 sessions respectively. See [fold boundaries, cluster characteristics and outcomes](BEL_V2_Phase07_HistoricalEvaluation.md).

Standardize R1, R5, R15, ADX, VWAP distance, relative volume, NATR, realized volatility, band width and clock-adjusted NATR using only training means and standard deviations. Divide NATR by that minute's training median with the training overall median as fallback. No forward labels enter fitting. The first eligible hour bucket is short because of warm-up.

Minutes since open | Median NATR (%) | Median adjusted ratio
---|---:|---:
0–59 | 0.129 | 1.220
60–119 | 0.104 | 1.250
120–179 | 0.088 | 1.211
180–239 | 0.081 | 1.196
240–299 | 0.081 | 1.164
300–359 | 0.083 | 1.153
360–375 | 0.086 | 1.030

The intraday decline supports testing a clock adjustment. Ratios above one also suggest drift relative to training. Keep this out of rule thresholds pending independent evidence.

## Methods

- Four-center K-Means with 10 starts and four-component diagonal Gaussian mixture with three starts, seed 7. Reject nonconvergence.
- Four-state Gaussian HMM with fixed GMM emissions. Estimate transitions from adjacent training membership outer products with one pseudocount per cell. Smooth the start distribution with one count per state. Reset at every gap or session change. Multiply the predictive prior by the current emission, normalize and advance using the transition matrix. No backward pass, smoothing of historical states or sequence decoding.
- Rank states within each training fold by mean normalized ATR, V1 lowest through V4 highest. These rank labels can change composition across folds. Membership weights describe similarity to observed regimes and carry no directional probability interpretation.
- Separate two-sided Page CUSUM on training-standardized R1 with drift 0.5 and boundary 5. Reset at gaps and alarms. Up/down counts were 44/27, 37/27 and 49/19 across folds. These 203 changes have no validated event labels.

Method | Changes per session | Adjacent agreement (%)
---|---:|---:
trend | 25.74 | 91.731
volatility | 38.81 | 87.535
structure | 61.68 | 80.189
KMeans | 69.31 | 77.738
GMM | 66.81 | 78.541
HMM | 53.87 | 82.696

The HMM switched less often than either independent clustering method. Trend was most persistent. These tasks have different numbers and meanings of states. Persistence alone cannot qualify a model.

## Reproduction

Use the Python virtual environment, a read-only SQL_CONNECTION_STRING supplied securely, and the Historical API on loopback port 53847 with collectors off. Set REGIME_RUN to a fresh directory name. Run python -m src.bel_v2.regime.evaluate then python -m src.bel_v2.regime.change. Retain the exact input snapshot for comparison.

models/bel_v2_regime_experiments/R01 contains fold-60.npz, fold-80.npz and fold-100.npz with numerical parameters, evaluation.json with training profiles and evaluation results, and cusum.json. These files have no production registration.
