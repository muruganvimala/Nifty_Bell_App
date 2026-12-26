# BEL V2 Phase 2B · SQL and HTTP integration

2026-12-26 IST · Actual EF Core SQL Server provider and Release Kestrel API. The ten journal fixtures exist only in NiftyMarketData_BEL2B_20261226_233847_249. They are synthetic validation inputs. No live model results or profitability evidence.

## Physical verification on both databases

sys.indexes, sys.index_columns and INFORMATION_SCHEMA.COLUMNS matched the migration. All 19 columns were present.

| Columns | Type | Nullable |
|---|---|---|
| Id | uniqueidentifier | no |
| Symbol, ModelVersion, SignalType, Status | nvarchar(16), (64), (32), (16) respectively | no |
| TimestampUtc, RecordedUtc | datetimeoffset(7) | no |
| Inputs | nvarchar(max) | no |
| EntryUtc, FinishedUtc | datetimeoffset(7) | yes |
| EntryPrice | decimal(20,8) | yes |
| Reason, After3, After5, After10 | nvarchar(max) | yes |
| MaxAdverse, MaxFavorable | decimal(20,12) | no |
| Revision | int | no |

Enabled primary key PK_BelPaperSignals on Id. Enabled secondary indexes IX_BelPaperSignals_FinishedUtc_TimestampUtc and unique IX_BelPaperSignals_TimestampUtc_Symbol_ModelVersion_SignalType. Verified key order matches each name. EF migration 20261226125046_AddBelPaperSignals recorded exactly once on each database.

## Persistence and outcomes

The opt-in BelPaperRehearsalTests checks local instance identity, restricted database name pattern, restore history from a checksummed COPY_ONLY NiftyMarketData backup, distinct ID, level and pending migrations before any test inserts. It does not reference a runtime database secret. On an already seeded rehearsal it checks retained outcomes without reseeding. The ordinary read-only suite remains separate. Do not enable the fixture test for another database without explicit authorization.

- Ten signals include all five types. Four share one timestamp. Two NO_TRADE rows at that time have distinct model versions. A same-key insert was rejected by the repository, and a direct duplicate was independently rejected by SQL uniqueness enforcement.
- Verified null A/B probabilities and absent entries for NO_TRADE and UNAVAILABLE observations. Eight abstentions persisted. Rehearsal-specific versions distinguish fixtures from existing models.
- One test position at 2026-12-24 06:45 UTC used a deliberately high-precision fixture entry of 414.35001234. RecordedUtc preserved .1234567 and UTC offset. The worker logic read only later completed BEL minutes from the restored candles. Marks were checked after separate 3-, 5- and 10-minute cutoffs, without early marks. A missing 09:45 UTC bar on December 4 expired the other simulation without a three-minute mark. No candle was inserted or changed.
- The ten-minute price was fractionally lower than the artificial reference. WON tests direction logic only. This is not an executable return. Final revision 3, maximum adverse 0.001086008559 and favorable 0.000362042562 were reloaded from SQL.

| Horizon | UTC mark | Actual restored close | Fractional simulated short return |
|---:|---|---:|---:|
| 3 | 2026-12-24T06:48:00+00:00 | 414.6 | -0.0006033248523107791 |
| 5 | 2026-12-24T06:50:00+00:00 | 414.45 | -0.0002413120719734742 |
| 10 | 2026-12-24T06:55:00+00:00 | 414.35 | 2.9781584729082284e-8 |

## HTTP checks

The same 15 requests were verified first against the populated rehearsal and then against the empty main database. Each controlled process used a loopback port and disabled collectors and workers. Main checks also passed again after enabling the Development journal worker. The temporary APIs were stopped. No OFFSET/FETCH errors or 503s. Responses below are from GET /api/paper-trading/bel/.

| Relative URL | Isolated | Main |
|---|---|---|
| coverage | 200 · JSON | 200 · JSON |
| performance | 200 · JSON | 200 · JSON |
| signals | 200 · 10 rows | 200 · 0 rows |
| signals/latest | 200 · JSON | 204 empty body |
| signals?signalType=ABSENT | 200 · 0 rows | 200 · 0 rows |
| signals?signalType=NO_TRADE | 200 · 4 rows | 200 · 0 rows |
| signals?signalType=UNAVAILABLE | 200 · 2 rows | 200 · 0 rows |
| signals?signalType=no_trade&skip=1&take=2 | 200 · 2 rows | 200 · 0 rows |
| signals?skip=-1 | 400 · Invalid pagination. | 400 · Invalid pagination. |
| signals?skip=10 | 200 · 0 rows | 200 · 0 rows |
| signals?skip=5&take=2 | 200 · 2 rows | 200 · 0 rows |
| signals?skip=5&take=5 | 200 · 5 rows | 200 · 0 rows |
| signals?take=0 | 400 · Invalid pagination. | 400 · Invalid pagination. |
| signals?take=5 | 200 · 5 rows | 200 · 0 rows |
| signals?take=501 | 400 · Invalid pagination. | 400 · Invalid pagination. |

The default list contained ten distinct IDs in descending UTC time. Two five-row pages reconstructed it in the same order. The offset-five two-row result matched the expected slice and latest matched the first ID. The optional signalType filter normalizes input and uses SQL parameters before ranking. Invalid pagination was rejected before SQL. No API key, tokens or full headers are captured.

### Rehearsal response excerpts

Latest signal, selected JSON fields:

```json
{
  "id": "adf0d944-e2de-44dc-9216-7fe576a7daf9",
  "symbol": "BEL",
  "timestampUtc": "2026-12-24T06:45:00+00:00",
  "timestampIst": "2026-12-24T12:15:00+05:30",
  "signalType": "UNAVAILABLE",
  "modelVersion": "REHEARSAL-2B",
  "status": "NO_TRADE"
}
```

Actual performance.overall and coverage:

```json
{
  "overall": {
    "minutes": 10,
    "totalSignals": 10,
    "evaluatedSignals": 9,
    "evaluatedTrades": 1,
    "wins": 1,
    "losses": 0,
    "winRate": 1,
    "precision": 1,
    "recall": 0.2,
    "averageReturn": 2.9781584729082284e-8,
    "medianReturn": 2.9781584729082284e-8,
    "maximumAdverseExcursion": 0.001086008559,
    "falseAlarmsPerSession": 0,
    "falseAlarmRate": 0
  },
  "coverage": {
    "totalSignals": 10,
    "open": 0,
    "completed": 1,
    "expired": 1,
    "noTrade": 8,
    "bothModels": 2,
    "missingOutcomes": 1,
    "byType": {
      "UNAVAILABLE": 2,
      "NO_TRADE": 4,
      "SUDDEN_FALL_RISK": 2,
      "STRONG_FALL_WARNING": 1,
      "EARLY_FALL_WARNING": 1
    },
    "sessions": [
      {
        "day": "2026-12-24",
        "signals": 9,
        "minutes": 6,
        "first": "2026-12-24T06:40:00+00:00",
        "last": "2026-12-24T06:45:00+00:00",
        "gaps": 0
      },
      {
        "day": "2026-12-04",
        "signals": 1,
        "minutes": 1,
        "first": "2026-12-04T09:45:00+00:00",
        "last": "2026-12-04T09:45:00+00:00",
        "gaps": 0
      }
    ]
  }
}
```

### Main response excerpts

Signals returned [] and latest returned 204 with no body. The three horizon entries were present. Rates remain null without observations.

```json
{
  "overall": {
    "minutes": 10,
    "totalSignals": 0,
    "evaluatedSignals": 0,
    "evaluatedTrades": 0,
    "wins": 0,
    "losses": 0,
    "winRate": null,
    "precision": null,
    "recall": null,
    "averageReturn": null,
    "medianReturn": null,
    "maximumAdverseExcursion": null,
    "falseAlarmsPerSession": null,
    "falseAlarmRate": null
  },
  "coverage": {
    "totalSignals": 0,
    "open": 0,
    "completed": 0,
    "expired": 0,
    "noTrade": 0,
    "bothModels": 0,
    "missingOutcomes": 0,
    "byType": {},
    "sessions": []
  }
}
```

[Migration report](BEL_V2_Phase02B_Migration_Report.md) · [Backup record](BEL_V2_Phase02B_Backup_Recovery.md)
