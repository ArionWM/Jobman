IF EXISTS (
    SELECT 1
    FROM sys.columns c
    INNER JOIN sys.types t ON c.user_type_id = t.user_type_id
    WHERE c.object_id = OBJECT_ID('jm_jobs') AND c.name = 'NextExecuteTime' AND t.name = 'datetime'
)
BEGIN
    IF EXISTS (SELECT * FROM sys.indexes WHERE object_id = object_id('jm_jobs') AND NAME ='ix_jobs_NextExecuteTime')
        DROP INDEX ix_jobs_NextExecuteTime ON jm_jobs;

    ALTER TABLE jm_jobs ADD LastExecuteTimeUtc datetimeoffset NULL;
    ALTER TABLE jm_jobs ADD NextExecuteTimeUtc datetimeoffset NULL;

    EXEC(N'
    UPDATE jm_jobs
    SET
        LastExecuteTimeUtc = CASE WHEN LastExecuteTime IS NULL THEN NULL ELSE TODATETIMEOFFSET(CONVERT(datetime2, LastExecuteTime), ''+00:00'') END,
        NextExecuteTimeUtc = TODATETIMEOFFSET(CONVERT(datetime2, NextExecuteTime), ''+00:00'');
    ');

    ALTER TABLE jm_jobs DROP COLUMN LastExecuteTime;
    ALTER TABLE jm_jobs DROP COLUMN NextExecuteTime;

    EXEC sp_rename 'jm_jobs.LastExecuteTimeUtc', 'LastExecuteTime', 'COLUMN';
    EXEC sp_rename 'jm_jobs.NextExecuteTimeUtc', 'NextExecuteTime', 'COLUMN';

    ALTER TABLE jm_jobs ALTER COLUMN NextExecuteTime datetimeoffset NOT NULL;

    CREATE INDEX ix_jobs_NextExecuteTime ON jm_jobs ([Status], [Pool], NextExecuteTime) WHERE (Status = 10);
END
