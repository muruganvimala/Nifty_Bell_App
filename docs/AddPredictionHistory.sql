BEGIN TRANSACTION;
GO

CREATE TABLE [PredictionHistory] (
    [Id] bigint NOT NULL IDENTITY,
    [Symbol] nvarchar(32) NOT NULL,
    [PredictionClass] nvarchar(8) NOT NULL,
    [DownProbability] float NOT NULL,
    [SidewaysProbability] float NOT NULL,
    [UpProbability] float NOT NULL,
    [InputCandleTimeUtc] datetimeoffset NOT NULL,
    [PredictionTimeUtc] datetimeoffset NOT NULL,
    [ModelVersion] nvarchar(32) NOT NULL,
    [ModelHash] nvarchar(64) NOT NULL,
    [DataQuality] nvarchar(128) NOT NULL,
    [VolumeStatus] nvarchar(32) NOT NULL,
    [InferenceDurationMs] bigint NOT NULL,
    [AsOfUtc] datetimeoffset NULL,
    CONSTRAINT [PK_PredictionHistory] PRIMARY KEY ([Id])
);
GO

CREATE UNIQUE INDEX [IX_PredictionHistory_Symbol_ModelVersion_InputCandleTimeUtc] ON [PredictionHistory] ([Symbol], [ModelVersion], [InputCandleTimeUtc]);
GO

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261226023114_AddPredictionHistory', N'8.0.22');
GO

COMMIT;
GO

