# BEL paper journal usage

Capture defaults to off. The existing models currently abstain. The panel can show warning scores and measured probabilities even when no trade opens. No orders are supported.

## Database preparation

Review [AddBelPaperSignals.sql](AddBelPaperSignals.sql) before applying migration 20261226125046_AddBelPaperSignals. It follows AddPredictionHistory. The generated forward script adds only the journal, its two indexes and the EF history record. The script has no database selector. Verify the actual SQL Express server and NiftyMarketData on the active connection before any approved application. The design-time factory can default to LocalDB. Do not rely on that fallback. No database update was executed during development.

## Configuration after schema approval

Set Bel:PaperTradingEnabled to true in API Development configuration to enable capture and settlement. Leave it false until the table exists. Capture requires the existing BEL market feed with SmartApi:HostedCollectorEnabled and Bel:LiveEnabled enabled during an approved market-data session. Enabling the journal alone never starts a feed. Configure Nse:Holidays and the existing five-minute prediction and pressure inputs. No credentials are required by the journal itself.

The existing V1 inference adapter runs from the Python project root. If it is not already running, use the following.

```powershell
.\.venv\Scripts\python.exe -m uvicorn src.bel_early_api:app --host 127.0.0.1 --port 8190
```

MLInference:BelMinuteBaseUrl should point to that service. Restart the .NET API on the dashboard proxy target port 5193 after configuration. Restart npm start from app/frontend so the new /api/paper-trading/bel/** proxy takes effect. Other simulated portfolio routes retain their existing backend. The market dashboard displays an all-session journal below the charts, hidden during replay. Its SignalR subscription reuses the BEL group and refreshes on BelPaperSignalCreated and BelPaperSignalEvaluated, reconnection and a one-minute fallback timer.

## Read-only checks

```powershell
$base = 'http://127.0.0.1:5193/api/paper-trading/bel'
Invoke-RestMethod "$base/signals?take=10&skip=0"
Invoke-RestMethod "$base/signals/latest"
Invoke-RestMethod "$base/performance"
Invoke-RestMethod "$base/coverage"
```

Signals use newest-first pagination, default 50 and maximum 500. Latest returns HTTP 204 for an empty journal. Invalid pagination returns 400. SQL unavailability or a missing migration returns 503. Summary metrics are all-session. The database must be configured. Null rates indicate an empty denominator. Coverage gaps count skipped minute slots between the first and last captured event of each observed session. The report cannot identify completely missing days or missing opening and closing segments on its own. Compare with expected exchange sessions and collector health.

For a first supervised session verify UTC/IST conversion, distinct IDs, both model hashes when available, abstention reasons and marks after the correct bar closes. Check SQL against notifications and verify the absence of positions while thresholds are null. Do not lower thresholds to produce samples.
