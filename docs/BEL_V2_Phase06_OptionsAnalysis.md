# Phase 6 · Options and divergence

Each chain belongs to one expiry. Strike and side, actual instrument token, moneyness, raw quote clocks, volume, OI, nullable Greeks and quality accompany each observed or missing leg. Compare the returned strikes with the contract master. An absent counterpart has no synthetic zero leg. The coverage denominator counts both sides at every listed strike for that expiry. The numerator counts fresh OI legs with volume. The default does not include next expiry.

PCR_OI is the sum of fresh put OI divided by summed fresh call OI. PCR_Volume uses fresh cumulative traded quantities. Missing sides and zero denominators give null. Each ratio covers only the returned eligible legs. FULL_CHAIN_PCR requires all expected legs. Otherwise label PARTIAL_CHAIN_PCR. A fixture with 150,000 puts to 100,000 calls yields 1.5. This is independent of whether the contracts were bought or written.

For 1, 5, 15 and 30 minutes, intersect current identities with fresh observations at the cutoff and recompute both ratios over that identical set. Report current minus reference with matched token list. A new leg cannot contribute a change until it has a reference. One-minute strike-level changes use each contract's own reference. Side changes sum eligible matched differences. Report ATM OI, maximum OI, largest positive and negative changes, peak OI divided by observed side total and signed strike distance from ATM.

## Optional provider fields

BelProviderGreeks.Accept ingests an externally timestamped, successful BEL optionGreek response by exact expiry, strike in rupees and side. A trusted exchange timestamp is required separately. The disabled-by-default adapter does not issue HTTP requests. Each field carries source, exchange and availability clocks. Only eligible two-sided, recent liquid legs contribute. Invalid deltas outside [-1,1], negative gamma or vega and nonpositive IV are excluded. No pricing model or interest/dividend assumptions. Confirm units before comparing across captures.

ATM IV is the mean of CE and PE IV at the same strike. Put minus call is reported separately. One-minute change and second difference keep the same strike. Skew compares the nearest symmetric OTM put and call around ATM. Next minus front IV compares pairs at identical strikes across the two expiries when enabled. Missing inputs yield null. IV status is UNAVAILABLE without a valid pair.

## Divergence

One-minute descriptors cover falling spot with stable futures, rising spot with weakening basis, falling spot with increasing OI, rising spot with decreasing OI, small absolute spot change with unusual matched volume acceleration, falling spot with rising IV, basis contraction or expansion, matched OI PCR jump and concentrated near-ATM OI change. Defaults use 0.05% for stable price, 10,000 volume acceleration, 0.1 absolute PCR change, and at least 10,000 absolute ATM change representing half or more of observed absolute changes. Opposing book and futures signs are recorded separately. Inspect the accompanying spot, futures, front chain and optional microstructure context. Unobserved conditions are not negative evidence. These descriptors do not change NO_TRADE or the production models.
