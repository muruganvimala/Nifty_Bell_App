# BEL baseline results

Historical SQL sample from July 1 through December 24, 2026. 6,089 labeled examples from 122 usable sessions. Sessions are split chronologically without shuffling. The 73 training dates end October 13, 24 validation dates span October 14 through November 18, and 25 test dates run November 19 through December 24. Test size is 1,267. All features use completed bars through the cutoff. Labels require three later same-session bars. Adjacent examples overlap, so they are dependent.

Direction uses the third subsequent close relative to the input close. The risk label tests whether any of the next three lows falls at least the specified fraction below the input close. The threshold pair minimizes the sum of absolute deviations from one-third SIDEWAYS and 10% risk prevalence in training only. This is a sample balance heuristic. No profitability objective was used.

| Direction band | Fall threshold | Train DOWN, SIDEWAYS, UP | Train NORMAL, risk |
|---|---|---|---|
| 0.05% | 0.30% | [1311, 1122, 1213] | [3363, 283] |
| 0.10% | 0.50% | [867, 1955, 824] | [3593, 53] |
| 0.15% | 0.75% | [555, 2548, 543] | [3640, 6] |

Selected a ?0.05% band and a 0.30% fall over 15 minutes. Direction classes in order are DOWN, SIDEWAYS, UP. Risk classes in order are NORMAL, SUDDEN_FALL_RISK. Precision, recall and prediction counts use those orders. Matrix rows represent actual labels and columns represent predictions. FPR measures false alarms among actual normal examples. Scores below are calculated from integer confusion counts.

BEARISH and SUDDEN_FALL_RISK map to DOWN, BULLISH to UP and NEUTRAL to SIDEWAYS. Only SUDDEN_FALL_RISK is positive for the binary task. The rule score counts bearish conditions out of seven. It is not a calibrated probability.

## Direction


| Evaluation | Accuracy | Balanced accuracy | Macro F1 | Precision | Recall | FPR | Predictions | Confusion |
|---|---|---|---|---|---|---|---|---|
| Rules validation | 37.24% | 34.94% | 0.343 | 43.62%, 22.30%, 39.93% | 52.50%, 27.09%, 25.24% | - | [603, 305, 268] | [[263, 135, 103], [125, 68, 58], [215, 102, 107]] |
| Rules test | 32.28% | 31.96% | 0.317 | 33.69%, 28.53%, 33.92% | 41.13%, 28.85%, 25.89% | - | [564, 361, 342] | [[190, 145, 127], [155, 103, 99], [219, 113, 116]] |

## Risk


| Evaluation | Accuracy | Balanced accuracy | Macro F1 | Precision | Recall | FPR | Predictions | Confusion |
|---|---|---|---|---|---|---|---|---|
| Rules validation | 58.08% | 44.08% | 0.438 | 81.07%, 11.57% | 64.97%, 23.20% | 35.03% | [787, 389] | [[638, 344], [149, 45]] |
| Rules test | 72.30% | 54.27% | 0.498 | 92.65%, 10.79% | 75.84%, 32.69% | 24.16% | [952, 315] | [[882, 281], [70, 34]] |

The rules detected 34 of 104 test falls and produced 281 false alarms. Direction was correct on 409 of 1,267 examples. These are historical out-of-sample results only. See BEL_Model_Design.md for volume handling, configuration and coverage.
