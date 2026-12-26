# HistoricalPredictionReplay

From the .NET solution root in PowerShell, run a single historical decision with real SQL candles.

```powershell
.\HistoricalPredictionReplay.ps1 -TradingDate 2026-12-24 -PredictionTime '14:00 IST' -WarmupMode PreviousSession -PreviousCandles 50
.\HistoricalPredictionReplay.ps1 -Symbol NIFTY -TradingDate 2026-12-24 -PredictionTime 14:00 -WarmupMode CurrentSession
```

The script reads the API project's MarketData User Secret, uses Windows authentication and ODBC Driver 17, and invokes the Python project's virtual environment. Use -PythonRoot to override the local Python project path. The replay runs in process without starting HTTP services or a broker connection. It only selects SQL data. It uses the same V1 adapter, model and volume handling as /predict.

- PredictionTime is the decision clock in IST. Only five-minute bars ending at or before that time qualify. At 14:00, the last start is 13:55.
- PreviousSession loads the final 1–75 bars (default 50) of the most recent earlier session in SQL. The date is reported because an entire missing session cannot be inferred from stored rows. CurrentSession uses zero prior bars.
- Both ranges require finalized HistoricalValidated rows in every expected slot. Invalid data or missing history causes a nonzero exit. No rows are filled or retimed.
- V1 resets on an overnight gap. For eligible predictions, the replay builds features with prior context and verifies that current-session features equal the session-only calculation before calling the unchanged V1 adapter. The earliest eligible decision is 13:25 IST, when the 13:20 bar has closed. A 15:30 decision is outside the window because the latest bar starts at 15:25.
- A normal warm-up or window refusal returns JSON with status unavailable. Inference latency excludes SQL and the feature comparison. Output is historical and is never persisted as live data.
