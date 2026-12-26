# BEL model evaluation

Historical SQL sample from July 1 through December 24, 2026. 6,089 labeled examples from 122 usable sessions. Sessions are split chronologically without shuffling. The 73 training dates end October 13, 24 validation dates span October 14 through November 18, and 25 test dates run November 19 through December 24. Test size is 1,267. All features use completed bars through the cutoff. Labels require three later same-session bars. Adjacent examples overlap, so they are dependent.

Direction uses the third subsequent close relative to the input close. The risk label tests whether any of the next three lows falls at least the specified fraction below the input close. The threshold pair minimizes the sum of absolute deviations from one-third SIDEWAYS and 10% risk prevalence in training only. This is a sample balance heuristic. No profitability objective was used.

| Direction band | Fall threshold | Train DOWN, SIDEWAYS, UP | Train NORMAL, risk |
|---|---|---|---|
| 0.05% | 0.30% | [1311, 1122, 1213] | [3363, 283] |
| 0.10% | 0.50% | [867, 1955, 824] | [3593, 53] |
| 0.15% | 0.75% | [555, 2548, 543] | [3640, 6] |

Selected a ?0.05% band and a 0.30% fall over 15 minutes. Direction classes in order are DOWN, SIDEWAYS, UP. Risk classes in order are NORMAL, SUDDEN_FALL_RISK. Precision, recall and prediction counts use those orders. Matrix rows represent actual labels and columns represent predictions. FPR measures false alarms among actual normal examples. Scores below are calculated from integer confusion counts.

Each expanding fold uses earlier dates within the first 97 dates. Validation fits training dates only. The held-out evaluation uses boosters refitted on train plus validation. Every fit measures class distribution before applying balanced class weights if the largest class exceeds twice the smallest. The two boosters use 90 boosting rounds, 12 leaves, minimum 40 samples per leaf, learning rate 0.04 and seed 42. Direction uses argmax and risk uses a 0.5 decision threshold.

## Direction

Development class counts [1812, 1373, 1637]. Weighting none. Version BEL-DIRECTION-a2ce01c54dc20c20. SHA-256 a2ce01c54dc20c20559c825c31f36c0f4d77c211fb26b7fb706e9fde29e3ab4b.

| Evaluation | Accuracy | Balanced accuracy | Macro F1 | Precision | Recall | FPR | Predictions | Confusion |
|---|---|---|---|---|---|---|---|---|
| Rules validation | 37.24% | 34.94% | 0.343 | 43.62%, 22.30%, 39.93% | 52.50%, 27.09%, 25.24% | - | [603, 305, 268] | [[263, 135, 103], [125, 68, 58], [215, 102, 107]] |
| Rules test | 32.28% | 31.96% | 0.317 | 33.69%, 28.53%, 33.92% | 41.13%, 28.85%, 25.89% | - | [564, 361, 342] | [[190, 145, 127], [155, 103, 99], [219, 113, 116]] |
| Expanding fold 1 | 30.53% | 30.70% | 0.301 | 29.51%, 34.21%, 28.15% | 41.42%, 29.25%, 21.41% | - | [532, 342, 302] | [[157, 120, 102], [168, 117, 115], [207, 105, 85]] |
| Expanding fold 2 | 36.90% | 35.82% | 0.358 | 39.45%, 30.74%, 37.84% | 43.76%, 27.21%, 36.47% | - | [507, 270, 399] | [[200, 99, 158], [132, 83, 90], [175, 88, 151]] |
| Expanding fold 3 | 39.54% | 35.29% | 0.347 | 44.20%, 25.20%, 37.92% | 48.70%, 12.35%, 44.81% | - | [552, 123, 501] | [[244, 51, 206], [115, 31, 105], [193, 41, 190]] |
| LightGBM validation | 39.54% | 35.29% | 0.347 | 44.20%, 25.20%, 37.92% | 48.70%, 12.35%, 44.81% | - | [552, 123, 501] | [[244, 51, 206], [115, 31, 105], [193, 41, 190]] |
| LightGBM test | 35.60% | 33.71% | 0.317 | 35.45%, 29.32%, 37.97% | 56.71%, 10.92%, 33.48% | - | [739, 133, 395] | [[262, 58, 142], [215, 39, 103], [262, 36, 150]] |

## Risk

Development class counts [4345, 477]. Weighting balanced. Version BEL-RISK-50893a9f08ac62f1. SHA-256 50893a9f08ac62f1aa7d3ca6815d34a66854676564209d8a046687a40c433461.

| Evaluation | Accuracy | Balanced accuracy | Macro F1 | Precision | Recall | FPR | Predictions | Confusion |
|---|---|---|---|---|---|---|---|---|
| Rules validation | 58.08% | 44.08% | 0.438 | 81.07%, 11.57% | 64.97%, 23.20% | 35.03% | [787, 389] | [[638, 344], [149, 45]] |
| Rules test | 72.30% | 54.27% | 0.498 | 92.65%, 10.79% | 75.84%, 32.69% | 24.16% | [952, 315] | [[882, 281], [70, 34]] |
| Expanding fold 1 | 88.01% | 48.84% | 0.488 | 93.65%, 4.05% | 93.56%, 4.11% | 6.44% | [1102, 74] | [[1032, 71], [70, 3]] |
| Expanding fold 2 | 72.79% | 58.33% | 0.538 | 91.27%, 17.35% | 76.81%, 39.84% | 23.19% | [882, 294] | [[805, 243], [77, 51]] |
| Expanding fold 3 | 52.38% | 50.39% | 0.450 | 83.71%, 16.73% | 53.36%, 47.42% | 46.64% | [626, 550] | [[524, 458], [102, 92]] |
| LightGBM validation | 52.38% | 50.39% | 0.450 | 83.71%, 16.73% | 53.36%, 47.42% | 46.64% | [626, 550] | [[524, 458], [102, 92]] |
| LightGBM test | 56.67% | 57.14% | 0.443 | 93.73%, 10.62% | 56.58%, 57.69% | 43.42% | [702, 565] | [[658, 505], [44, 60]] |

## Interpretation

The direction booster got 451 of 1,267 right. Always choosing the most frequent test class DOWN would get 462 right. Risk recall improved from 34 to 60 of 104, with false alarms increasing from 281 to 505. Only 60 of 565 model alerts corresponded to a labeled fall. Class weighting affects the raw scores. They have no demonstrated probability calibration. Keep both models experimental.

This sample covers less than six months, has incomplete market coverage and uses PSE as a broad proxy. There is no live accuracy evidence. Evaluate on later untouched dates, validate quote-volume alignment and confirm holiday coverage before relying on these outputs. Calibration and any new threshold selection need independent development data.
