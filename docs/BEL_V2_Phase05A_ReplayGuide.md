# BEL 5A · Offline replay and Python

Use an authorized copy or a fresh synthetic test partition. Root means the parent of synthetic, live or replay. Require one session per selection, otherwise pass SessionId. Do not combine capture modes.

## .NET CLI

From the solution root with ARCHIVE_FIXTURE pointing to a synthetic test root:

```powershell
dotnet run -c Release --project tools/BelArchiveReplay -- "Root=$env:ARCHIVE_FIXTURE" Mode=synthetic Symbol=BEL TradingDate=2026-12-21 Dataset=all ValidateOnly=true
dotnet run -c Release --project tools/BelArchiveReplay -- "Root=$env:ARCHIVE_FIXTURE" Mode=synthetic Symbol=BEL TradingDate=2026-12-21 FromTime=2026-12-21T04:45:00Z ToTime=2026-12-21T04:50:00Z ReplaySpeed=0 Dataset=all ValidateOnly=false
```

FromTime and ToTime are inclusive ISO instants. ReplaySpeed 0 runs unpaced, 1 follows recorded receipt delays, 2 doubles speed. Filters warm the engine using earlier records before counting selected results. ValidateOnly checks selected datasets without predictions. Diagnostics are validation-only. Exit 0 means no detected differences, 2 means mismatches and 1 means rejected input. Review counts as well as exit status. A dataset with zero active events can be empty.

The CLI constructs isolated Phase 3, 4 and 5 calculators and a virtual clock. It resets at segment boundaries and compares mapped values including quote/flow identity, classification, conditions and event transitions. Generated event GUIDs are execution-specific and excluded from equality. Only complete sessions qualify. The CLI uses default research settings. Non-default thresholds or differences between recorded availability and the original processing clock can cause legitimate mismatches. Do not treat a comparison as validation of provider accuracy. The CLI does not start Kestrel, a broker session, the prediction service or the journal.

## Python research environment

From the Python project use a separate environment with src/bel_v2/requirements-research.txt. The reader imports no training code. Use the root from the synthetic benchmark log in BEL_FIXTURE.

```python
import os
from decimal import Decimal
from src.bel_v2.archive_reader import frames, load, point_in_time

root = os.environ["BEL_FIXTURE"]
groups = load(root, "2026-12-21", ["market_depth", "order_book", "order_flow", "liquidity"],
              mode="synthetic", symbol="BEL")
asof = point_in_time(groups, "2026-12-21T04:45:02Z")
price = Decimal(int(asof.iloc[-1].BidPrice1)) / 100
for batch in frames(root, "2026-12-21", "events", mode="synthetic"):
    print(len(batch))
```

Use frames for part-by-part analysis. Its duplicate-ID set grows with session length. load materializes requested groups and checks feature alignment. The reader checks partition identity, versions, checksums, duplicates, chronology and known sequence breaks. Some provider sequences may be absent. No missing levels are filled. Set start/end to aware instants and session to a single ID where needed. allow_incomplete is for manual investigation only. point_in_time admits both measurements and features only when TimestampUtc and AvailableAtUtc are at or before the decision. It uses an exact one-to-one identity join. Events and diagnostics are independent streams, deliberately excluded from the join. Filter events by availability before studying an earlier state. Avoid using future manifest totals or termination state as predictors.
