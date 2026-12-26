IF OBJECT_ID(N'[__EFMigrationsHistory]') IS NULL
BEGIN
    CREATE TABLE [__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
GO

CREATE TABLE [MarketCandles] (
    [Id] bigint NOT NULL IDENTITY,
    [Symbol] nvarchar(32) NOT NULL,
    [Interval] int NOT NULL,
    [StartUtc] datetimeoffset NOT NULL,
    [Open] decimal(18,4) NOT NULL,
    [High] decimal(18,4) NOT NULL,
    [Low] decimal(18,4) NOT NULL,
    [Close] decimal(18,4) NOT NULL,
    [Volume] decimal(20,4) NULL,
    [IsFinal] bit NOT NULL,
    CONSTRAINT [PK_MarketCandles] PRIMARY KEY ([Id])
);
GO

CREATE UNIQUE INDEX [IX_MarketCandles_Symbol_Interval_StartUtc] ON [MarketCandles] ([Symbol], [Interval], [StartUtc]);
GO

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261224170400_InitialMarketSchema', N'8.0.22');
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

CREATE TABLE [MarketCollectionStatuses] (
    [Symbol] nvarchar(32) NOT NULL,
    [Interval] int NOT NULL,
    [Status] nvarchar(24) NOT NULL,
    [RequestedFromDate] date NOT NULL,
    [RequestedToDate] date NOT NULL,
    [ProcessedFromDate] date NULL,
    [ProcessedToDate] date NULL,
    [InsertedCandles] int NOT NULL,
    [SkippedDuplicates] int NOT NULL,
    [FailedRequests] int NOT NULL,
    [LastSuccessfulUpdateUtc] datetimeoffset NULL,
    [Error] nvarchar(512) NULL,
    CONSTRAINT [PK_MarketCollectionStatuses] PRIMARY KEY ([Symbol], [Interval])
);
GO

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261225003732_AddMarketCollectionStatuses', N'8.0.22');
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

ALTER TABLE [MarketCollectionStatuses] ADD [UpdatedAtUtc] datetimeoffset NOT NULL DEFAULT '0001-01-01T00:00:00.0000000+00:00';
GO

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261225004253_AddCollectionStatusUpdatedAt', N'8.0.22');
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

ALTER TABLE [MarketCandles] ADD [DataQuality] int NOT NULL DEFAULT 0;
GO

ALTER TABLE [MarketCandles] ADD [ObservedTickCount] int NOT NULL DEFAULT 0;
GO

CREATE TABLE [MarketLiveCollectorStatuses] (
    [Symbol] nvarchar(32) NOT NULL,
    [ConnectionState] nvarchar(24) NOT NULL,
    [LastSuccessfulTickUtc] datetimeoffset NULL,
    [LastFinalizedOneMinuteUtc] datetimeoffset NULL,
    [LastFinalizedFiveMinuteUtc] datetimeoffset NULL,
    [ReconnectionCount] int NOT NULL,
    [ProcessingErrors] int NOT NULL,
    [MissingDataDetected] bit NOT NULL,
    [LastGapUtc] datetimeoffset NULL,
    [Detail] nvarchar(512) NULL,
    [UpdatedAtUtc] datetimeoffset NOT NULL,
    CONSTRAINT [PK_MarketLiveCollectorStatuses] PRIMARY KEY ([Symbol])
);
GO

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261225011613_AddLiveCollectorStatusAndCandleQuality', N'8.0.22');
GO

COMMIT;
GO

