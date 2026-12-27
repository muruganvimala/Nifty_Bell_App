# Phase 6 · Futures measurements

All prices use decimal rupees. Volumes and OI are provider counts without lot conversion. Null indicates missing or ineligible data. Basis is current future minus BEL spot. Basis percent is 100 times basis divided by positive spot. Positive, negative and zero are premium, discount and par. Calendar spread is next minus current future. Days to expiry are IST calendar days. Spread is ask minus bid. Visible liquidity is the sum of best bid and ask quantities, with two-sided positive depth and a default maximum 5% bid-relative spread required for the liquid flag.

For a one-minute comparison compute basis change as current basis minus earlier basis, return as 100 times price difference divided by previous price, and divergence as futures return minus spot return. Compute OI change as current minus reference and percentage as 100 times change divided by positive reference OI. Price and OI for positioning come from the same instrument packets. OI and cumulative-volume acceleration are current minus twice the one-minute value plus the two-minute value. A volume reset invalidates acceleration. No interpolation.

| Reference | Meaning |
|---|---|
| previousSession | Last observed same-contract packet available by prior trading close with fresh OI at close. In-memory only, unavailable after a process restart. |
| intraday | First eligible observation since session start or continuity reset, possibly later than open. |
| 1m, 5m, 15m and configured windows | Latest eligible sample available at or before decision minus window. Output includes actual exchange timestamps. |

Use a per-contract bounded history of last samples per availability second. If replacement leaves no eligible sample before the cutoff, use an older eligible observation or null. No later observation may be joined. The full raw quote archive remains separate. Default maximum ages are five seconds for quote and OI, 30 seconds for last trade, 60 seconds for Greeks and three seconds for microstructure context. OI freshness is a packet proxy. A current quote does not establish a recent trade. Mode 2 spot uses quote price with null last-trade time.

Default absolute price and OI movements must reach 0.05% and 0.1%. Both positive give LONG_BUILDUP_CANDIDATE. Falling price with rising OI gives SHORT_BUILDUP_CANDIDATE. Both negative give LONG_UNWINDING_CANDIDATE. Rising price with falling OI gives SHORT_COVERING_CANDIDATE. Otherwise report NEUTRAL, STALE, UNAVAILABLE or INSUFFICIENT_DATA as appropriate. These are descriptive hypotheses without trader identity or probability.

Offline examples include ₹410 spot and ₹412 futures giving ₹2 and 0.487805%. ₹414 to ₹410 with 100,000 to 120,000 OI gives +20,000, +20% and short buildup. ₹410 to ₹415 with 120,000 to 100,000 gives short covering.
