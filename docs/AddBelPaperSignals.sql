BEGIN TRANSACTION;
GO

CREATE TABLE [BelPaperSignals] (
    [Id] uniqueidentifier NOT NULL,
    [Symbol] nvarchar(16) NOT NULL,
    [ModelVersion] nvarchar(64) NOT NULL,
    [SignalType] nvarchar(32) NOT NULL,
    [TimestampUtc] datetimeoffset NOT NULL,
    [RecordedUtc] datetimeoffset NOT NULL,
    [Inputs] nvarchar(max) NOT NULL,
    [EntryUtc] datetimeoffset NULL,
    [EntryPrice] decimal(20,8) NULL,
    [Status] nvarchar(16) NOT NULL,
    [Reason] nvarchar(max) NULL,
    [FinishedUtc] datetimeoffset NULL,
    [After3] nvarchar(max) NULL,
    [After5] nvarchar(max) NULL,
    [After10] nvarchar(max) NULL,
    [MaxAdverse] decimal(20,12) NOT NULL,
    [MaxFavorable] decimal(20,12) NOT NULL,
    [Revision] int NOT NULL,
    CONSTRAINT [PK_BelPaperSignals] PRIMARY KEY ([Id])
);
GO

CREATE INDEX [IX_BelPaperSignals_FinishedUtc_TimestampUtc] ON [BelPaperSignals] ([FinishedUtc], [TimestampUtc]);
GO

CREATE UNIQUE INDEX [IX_BelPaperSignals_TimestampUtc_Symbol_ModelVersion_SignalType] ON [BelPaperSignals] ([TimestampUtc], [Symbol], [ModelVersion], [SignalType]);
GO

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261226125046_AddBelPaperSignals', N'8.0.22');
GO

COMMIT;
GO

