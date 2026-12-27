# BEL 5A · Recovery and integrity

## Publication protocol

1. A unique session lease excludes other recovery workers for that writer. A WRITING manifest is created for each enabled dataset and day. Different writers own different session IDs and part GUIDs.
2. Write part-GUID.parquet.partial exclusively in its destination directory. Finish the serializer and flush the file to disk. Reopen the footer and verify the generated schema and total row count. Calculate file size, uncompressed column bytes, sequence/time bounds and SHA-256.
3. Write the part metadata receipt through a flushed unique temporary sibling and replace by rename. Publish the part by same-directory non-overwriting rename. Append its entry to the session inventory, then replace manifest.json using the same flushed-temporary protocol.
4. A normal shutdown completes the producer channel, drains buffered batches up to DrainSeconds and finalizes manifests. WRITING is never a complete input. Diagnostics for invalid observations or discontinuities force INCOMPLETE. Archive losses force DEGRADED. Completed files are immutable. The writer has no deletion endpoint or retention worker.

## On restart

Recovery inspects the selected mode only. It skips sessions with active leases. It checks registered parts by SHA-256, size, footer, schema, row count, identity, mode and time ordering inside observations. An unregistered final file requires its matching validated receipt. Registration is idempotent and the recovered session stays INCOMPLETE. A stale WRITING marker, temporary or partial file also prevents completion. A corrupt part, conflicting inventory or missing receipt quarantines the session logically as CORRUPTED. Unreadable manifest metadata increments integrity problems. Preserve such files for manual investigation. No auto-repair of content and no automatic deletion. An interrupted write before a manifest exists can require manual examination of the directory.

Investigate on a separate copy. Preserve original paths, sizes, digests and writer logs. Compare the receipt and manifest against independent evidence. Determine whether records or entire parts are missing and reconcile segment boundaries. Do not label a partial session complete to force replay. The API's integrity timestamp is the last startup scan, not a continuous background scrub. Local checksums detect accidental changes. They do not authenticate a directory controlled by an attacker.

## Capacity and failure envelope

The websocket never waits for an archive write. One immutable observation envelope may produce multiple rows. Accepted counts attempts, queued counts admitted envelopes, written counts fully flushed envelopes, failed counts unsuccessful batch envelopes, dropped counts rejected admissions, pending is queued − written − failed. Manifest row totals are authoritative per dataset. A batch can commit some immutable parts before another dataset fails. Health uses a conservative failed batch count. Queue peak is a sampled high-water mark.

Disk space is checked before flush and each part. IO exceptions retry with 100 and 200 ms backoff. Exhaustion or low space stops the writer, leaves market calculations running and records degraded counters and affected time bounds. Missing intervals are conservative coalesced ranges. Gap diagnostics mark the point where a break became visible, not an inferred number of exchange events. Process-wide archive losses conservatively affect every open dataset inventory. Recovery must be supervised after restoring space or permissions.

A crash may lose the channel backlog, current batch, in-memory loss counters and unsaved transitions. Failure before the first successful filesystem write can leave no durable record at all. The disk reserve is not a durability guarantee. Rename and flush also depend on OS and device durability. A full or unavailable volume may prevent writing the degradation marker. Monitor the status endpoints externally. A clean process drain cannot prove feed completeness.
