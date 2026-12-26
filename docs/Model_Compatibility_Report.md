# Model compatibility report

Inspected artifact: `D:\Personal\Project_tut\NiftyLightGBM_App\models\nifty_lightgbm.joblib`.

| Check | Result |
| --- | --- |
| Bundle format | v1; required keys present |
| Sidecar feature count | 75 |
| Bundle feature count | 75 |
| Bundle names equal sidecar, in order | Yes |
| Estimator type | `lightgbm.sklearn.LGBMClassifier` |
| Estimator input count / feature names | 75 / match |
| Bundle and estimator classes | `[0, 1, 2]` |
| Class mapping | 0 DOWN, 1 SIDEWAYS, 2 UP |
| Artifact SHA-256 | `93b02124e8b7560cbe3474919dd208bcae243b00a8e5e4f914525463829d9170` |

The model uses the original `src/prediction/predict.py` implementation and
does not retrain or rewrite artifacts. Its probability outputs are returned
as measured from `predict_proba`. Runtime model version is the artifact
SHA-256. An existing deserialization warning reports LabelEncoder was
serialized with scikit-learn 1.9.1 and loaded under 1.10.0; see the
limitations in `ML_Integration_Report.md`.

## Exact ordered V1 feature names

`open, high, low, close, candle_body, candle_body_pct, upper_wick,
lower_wick, candle_range, candle_range_pct, is_bullish, is_bearish,
previous_candle_return, consecutive_bullish, consecutive_bearish, inside_bar,
bullish_engulfing, bearish_engulfing, return_1, return_3, return_6, return_12,
ema_5, close_to_ema_5, ema_9, close_to_ema_9, ema_20, close_to_ema_20,
ema_50, close_to_ema_50, rsi_7, rsi_14, roc_3, roc_6, roc_12, roc_24, macd,
macd_signal, macd_histogram, atr_14, atr_pct, bollinger_middle,
bollinger_upper, bollinger_lower, bollinger_width, bollinger_percent_b,
adx_14, minute_of_day, day_of_week, session_progress, distance_to_high_12,
distance_to_low_12, rolling_range_12, rolling_support_12,
rolling_resistance_12, distance_to_support_12, distance_to_resistance_12,
distance_to_high_36, distance_to_low_36, rolling_range_36, rolling_support_36,
rolling_resistance_36, distance_to_support_36, distance_to_resistance_36,
higher_high, higher_low, lower_high, lower_low, structure_trend, bullish_bos,
bearish_bos, bullish_choch, bearish_choch, liquidity_sweep_high,
liquidity_sweep_low`.
