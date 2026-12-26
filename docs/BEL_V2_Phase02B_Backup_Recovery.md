# BEL V2 Phase 2B · Backup and recovery record

2026-12-26 IST · Source DESKTOP-8IQS2SO\SQLEXPRESS123 / NiftyMarketData. SQL Server Express 10.50.4000.0, compatibility 100. No replacement of existing files or databases.

## Verified backup

- New full database backup, COPY_ONLY, CHECKSUM, NOINIT, NOFORMAT. Registered instance backup directory and absence of the destination file verified before creation. No existing backup overwritten.
- Path `C:\Program Files\Microsoft SQL Server\MSSQL10_50.SQLEXPRESS123\MSSQL\Backup\NiftyMarketData_BEL2B_20261226_233847_249_COPY_ONLY.bak`
- Backup set name `NiftyMarketData_BEL2B_20261226_233847_249`, type D, position 1. SQL Server recorded both start and finish at 2026-12-26 23:38:48 IST.
- Backup set size 13,537,280 bytes. Physical file 13,565,952 bytes including media overhead. SHA-256 **B9F09430D73B6C373D70D3F13163407B5B236019FF0EFF8EA1477A7272C34A0F**.
- msdb reported is_copy_only = 1 and has_backup_checksums = 1. RESTORE VERIFYONLY WITH CHECKSUM returned a valid set. RESTORE FILELISTONLY confirmed the two source logical files.
- SQL reported 28,540 MB free on C and 214,967 MB on D at precheck. Main data and log files were 13 and 5.5625 MiB respectively.

## Actual restoration

Restored set 1 WITH CHECKSUM, RECOVERY and two MOVE clauses. Verified that the new database and file names were unused before restore. No REPLACE option. SQL Server restored 1,643 pages.

| Resource | Retained location |
|---|---|
| Isolated database | NiftyMarketData_BEL2B_20261226_233847_249 |
| Data | `C:\Program Files\Microsoft SQL Server\MSSQL10_50.SQLEXPRESS123\MSSQL\DATA\NiftyMarketData_BEL2B_20261226_233847_249.mdf` |
| Log | `C:\Program Files\Microsoft SQL Server\MSSQL10_50.SQLEXPRESS123\MSSQL\DATA\NiftyMarketData_BEL2B_20261226_233847_249_log.ldf` |

The copy was online with ID 21, distinct from main ID 20. Both had compatibility 100. The five original table digests matched the source. CHECKDB reported no errors before migration or after rehearsal tests. The retained rehearsal database now contains the migration and ten synthetic journal records. **It is not a pristine rollback source.** The backup is the pre-migration source.

## Recovery guidance for a separately authorized incident

1. Preserve this file and its hash. Restrict access to the data and protect an independent copy according to local policy. The existing backup shares the data drive and does not protect against losing that drive.
2. Stop writers and capture the current state before considering fallback. Recheck file hash, backup headers, checksums, target identity and available space. Restore into another unique database with separate files. Never overwrite the main or rehearsal databases.
3. Verify integrity, pre-migration history, counts and the [baseline digests](BEL_V2_Phase02B_Migration_Report.md). Reconcile any writes since the backup. A restore from this set lacks the journal. Disable the worker for a pre-journal schema.
4. Repoint runtime and design-time settings only under separate approval. Do not treat the migration Down operation as a non-destructive fallback. It drops the journal.

No recovery cutover or cleanup was performed.
