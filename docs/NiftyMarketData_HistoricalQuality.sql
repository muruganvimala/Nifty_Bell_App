-- One-time correction for the two audited historical imports only.
-- Default is preview. Change @Apply only after explicit approval.
SET NOCOUNT ON;
SET XACT_ABORT ON;
DECLARE @Apply bit = 0;
IF @@SERVERNAME <> N'DESKTOP-8IQS2SO\SQLEXPRESS123' OR DB_NAME() <> N'NiftyMarketData'
    BEGIN RAISERROR('Wrong server or database.', 16, 1); RETURN; END;
IF @@TRANCOUNT <> 0 BEGIN RAISERROR('Use a dedicated connection.', 16, 1); RETURN; END;
BEGIN TRY
    BEGIN TRANSACTION;
    SELECT * INTO #before FROM dbo.MarketCandles WITH (UPDLOCK,HOLDLOCK);
    IF (SELECT COUNT(*) FROM #before) <> 2254 OR
       (SELECT COUNT(*) FROM #before WHERE Symbol='NIFTY' AND [Interval]=5 AND DataQuality=0
        AND DATEPART(TZOFFSET,StartUtc)=0 AND CONVERT(time,StartUtc)='10:05'
        AND CONVERT(date,StartUtc) IN ('20261218','20261221','20261222','20261223')) <> 4
        RAISERROR('Unexpected snapshot or exceptions.',16,1);
    DECLARE @eligible TABLE (Id bigint PRIMARY KEY, BarMinutes int);
    -- For these dates 09:15 to 15:30 IST is 03:45 to 10:00 UTC.
    ;WITH audit AS (
 SELECT c.*, COUNT(*) OVER(PARTITION BY Symbol,[Interval],StartUtc) AS copies,
 CONVERT(date,StartUtc) AS sessionDate, CONVERT(time(7),StartUtc) AS t
 FROM dbo.MarketCandles c WITH (UPDLOCK,HOLDLOCK)
), classified AS (
 SELECT *,CASE WHEN Symbol='NIFTY' AND copies=1 AND DataQuality=0 AND ObservedTickCount=0
 AND IsFinal=1 AND DATEPART(TZOFFSET,StartUtc)=0
 AND sessionDate IN ('20261218','20261221','20261222','20261223','20261224')
 AND t >= '03:45' AND t < '10:00' AND DATEPART(second,t)=0 AND DATEPART(nanosecond,t)=0
 AND (([Interval]=5 AND Id BETWEEN 1 AND 379 AND DATEPART(minute,t)%5=0)
 OR ([Interval]=1 AND Id BETWEEN 380 AND 2254))
 AND Low>0 AND [Open] BETWEEN Low AND High AND [Close] BETWEEN Low AND High
 AND (Volume IS NULL OR Volume>=0) THEN 1 ELSE 0 END AS eligible
 FROM audit
)
    INSERT INTO @eligible SELECT Id,[Interval] FROM classified WHERE eligible=1;
    SELECT BarMinutes,COUNT(*) AS EligibleRows FROM @eligible GROUP BY BarMinutes;
    IF (SELECT COUNT(*) FROM @eligible WHERE BarMinutes=1) <> 1875
        OR (SELECT COUNT(*) FROM @eligible WHERE BarMinutes=5) <> 375
        RAISERROR('Audited counts changed. Revalidate before applying.', 16, 1);
    IF @Apply=0
    BEGIN
        ROLLBACK TRANSACTION;
        RETURN;
    END;
    UPDATE c SET DataQuality=4
      FROM dbo.MarketCandles c INNER JOIN @eligible e ON e.Id=c.Id
      WHERE c.DataQuality=0;
    IF @@ROWCOUNT <> 2250 RAISERROR('Unexpected update count.', 16, 1);
    IF (SELECT COUNT(*) FROM dbo.MarketCandles c JOIN @eligible e ON c.Id=e.Id
        WHERE c.DataQuality=4) <> 2250 RAISERROR('Postcondition failed.', 16, 1);
    IF (SELECT COUNT(*) FROM dbo.MarketCandles) <> 2254
       OR (SELECT COUNT(*) FROM dbo.MarketCandles WHERE DataQuality=0) <> 4
       OR EXISTS(SELECT Id FROM #before EXCEPT SELECT Id FROM dbo.MarketCandles)
       OR EXISTS(SELECT * FROM #before WHERE CONVERT(time,StartUtc)='10:05'
                 EXCEPT SELECT * FROM dbo.MarketCandles)
        RAISERROR('Snapshot protection failed.',16,1);
    DROP TABLE #before;
    COMMIT TRANSACTION;
    SELECT @@TRANCOUNT AS OpenTransactions, XACT_STATE() AS TransactionState;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    DECLARE @err nvarchar(2048) = ERROR_MESSAGE();
    RAISERROR(N'%s',16,1,@err);
    RETURN;
END CATCH;
