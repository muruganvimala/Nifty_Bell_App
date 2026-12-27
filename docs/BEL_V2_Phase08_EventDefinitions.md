# BEL-MOVE-1 | events and clocks

## Observable lifecycle

One state machine per symbol and direction follows the finalized minute. Stage and event state have different meanings. Stage is the current raw classification, including NORMAL, WATCH, EARLY_FALL_WARNING, STRONG_FALL_WARNING, FALL_IN_PROGRESS and FALL_CONFIRMED or the corresponding RISE names. Insufficient warm-up returns INSUFFICIENT_DATA. Invalid data returns UNAVAILABLE. Only a new WARNING state counts as an emitted warning. A strong stage alone does not prove advance warning.

Two consecutive warning candidates qualify at the second decision. Keep an existing warning within one point of threshold. WATCH and warnings expire on loss of supporting evidence, on the ten-minute limit from event creation or at session end. Movement observations take precedence over starting a warning. An observed movement is ACTIVE or directly CONFIRMED and resolves when neither movement condition holds. Missing input or a gap invalidates open state. Repeated timestamps are rejected. The default three-minute cooldown after a warning or movement suppresses new warnings, while detection stays available. The event key freezes symbol, direction and first tracked observation timestamp. A live restart loses in-memory state. No historical warning is backdated into live history.

ObservationUtc denotes the completed minute. AvailableAtUtc denotes availability of regime inputs. DecisionUtc records calculation time and WarningCreatedUtc records first actual issue. DetectedUtc and ConfirmedUtc record observations seen by the engine. Historical SQL uses the minute close for these clocks where original receipt data is unavailable. This is an idealized replay and cannot establish live lead.

## Retrospective targets

Definitions in Python are configurable. Anchor P is the decision close. The barrier distance is P times 0.15%, 0.25%, 0.30%, 0.50%, 0.75% or 1%, or the preceding completed ATR14 times 1, 1.5, 2 or 2.5. Use h = 1, 3, 5 or 10 consecutive future minutes in the same session. No forward labels enter scoring. Exclude truncated windows, duplicates and discontinuities.

- Close. SUDDEN_FALL if final close ≤ P minus distance. SUDDEN_RISE if final close ≥ P plus distance. Record first close crossing only for a qualifying terminal window.
- Excursion. Evaluate future lowest low or highest high separately. Both directions can qualify.
- First. Compare the first minute reaching each intrabar barrier. Retain only the direction reached first. Exclude equal-minute double hits because the path inside the candle is unknown. Neither barrier reached is a negative.
- VOLATILITY_EXPANSION. Future highest high minus lowest low reaches the distance, irrespective of direction. The first crossing uses cumulative future range. The observable comparator is current true range / preceding ATR ≥2.

## Distinct events and lead

Within each session, direction, definition, threshold and horizon, merge overlapping or touching positive windows transitively. This prevents repeated hits inflating event counts, though adjacent independent moves may merge. Keep the first decision as the price reference, earliest member crossing and final member completion. Duration is minutes from inferred onset to completion. Maximum excursion is measured from the fixed first anchor through completion. Event IDs also encode the definition, horizon, unit and threshold. The retrospective ID is distinct from the live lifecycle ID.

Directional onset is the start of the uninterrupted same-direction close leg entering the first crossing, traced back at most h bars. For a wick or a range event use the start of the crossing minute when no longer leg applies. This is a retrospective convention, not tick-level ground truth. A warning must belong to a positive member window and strictly precede onset. At one minute the sole origin can coincide with onset, so the strict label cannot credit an advance alert for that crossing. Negative and zero onset leads are never successes. Report both onset minus warning and crossing minus warning in minutes. Later qualifying alerts are duplicates. The event ledger includes separate lifecycle detection and confirmation times when present.

Minute recall uses positive windows. Event advance coverage uses distinct early hits divided by distinct events. A late detection may still coincide with a positive minute. No return, excursion or lead reported here represents realized profit.
