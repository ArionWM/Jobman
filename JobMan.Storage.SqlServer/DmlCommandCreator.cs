using Microsoft.Data.SqlClient;
using System;

namespace JobMan.Storage.SqlServer;

internal class DmlCommandCreator : IDmlCommandCreator
{
    protected readonly SqlConnection connection;
    protected readonly SqlTransaction transaction;

    public DmlCommandCreator(SqlConnection connection)
    {
        this.connection = connection;
    }

    public DmlCommandCreator(SqlConnection connection, SqlTransaction transaction) : this(connection)
    {
        this.transaction = transaction;
    }

    protected object SqlValue(DateTimeOffset dateTime)
    {
        if (dateTime < JobmanHelperExtensions.MinDateTime)
            return Convert.DBNull;
        return dateTime;
    }

    protected object SqlValue(string value)
    {
        if (string.IsNullOrEmpty(value))
            return Convert.DBNull;
        return value;
    }

    protected object SqlValue(object value)
    {
        if (value == null)
            return Convert.DBNull;
        return value;
    }

    public SqlCommand CreateCommand()
    {
        SqlCommand command = connection.CreateCommand();
        command.Transaction = this.transaction;
        return command;
    }

    public virtual SqlCommand CreateInsert(IWorkItemDefinition workItemDefinition)
    {
        string sql =
            @"INSERT INTO [jm_jobs]
                    ([Type]
                    ,[Schedule]
                    ,[Pool]
                    ,[Cron]
                    ,[LastExecuteTime]
                    ,[NextExecuteTime]
                    ,[Status]
                    ,[Data]
                    ,[Tag])
                VALUES
                    (
                    @type
                    ,@schedule
                    ,@pool
                    ,@cron
                    ,@lastExecuteTime
                    ,@nextExecuteTime
                    ,@status
                    ,@data
                    ,@tag);

                SELECT cast( SCOPE_IDENTITY() as bigint);
                ";

        SqlCommand command = this.CreateCommand();
        command.CommandText = sql;
        command.Parameters.Add("@type", System.Data.SqlDbType.Int).Value = SqlValue(workItemDefinition.Type);
        command.Parameters.Add("@schedule", System.Data.SqlDbType.UniqueIdentifier).Value = SqlValue(workItemDefinition.Schedule);
        command.Parameters.Add("@pool", System.Data.SqlDbType.NVarChar).Value = SqlValue(workItemDefinition.Pool);
        command.Parameters.Add("@cron", System.Data.SqlDbType.NVarChar).Value = SqlValue(workItemDefinition.Cron);
        command.Parameters.Add("@lastExecuteTime", System.Data.SqlDbType.DateTimeOffset).Value = SqlValue(workItemDefinition.LastExecuteTime);
        command.Parameters.Add("@nextExecuteTime", System.Data.SqlDbType.DateTimeOffset).Value = SqlValue(workItemDefinition.NextExecuteTime);
        command.Parameters.Add("@status", System.Data.SqlDbType.Int).Value = SqlValue(workItemDefinition.Status);

        string dataJson = JobManGlobals.WorkServerOptions.WorkItemDefinitionSerializer.ToJson(workItemDefinition.Data);
        command.Parameters.Add("@data", System.Data.SqlDbType.NVarChar).Value = SqlValue(dataJson);
        command.Parameters.Add("@tag", System.Data.SqlDbType.NVarChar).Value = SqlValue(workItemDefinition.Tag);
        return command;
    }

    public virtual SqlCommand CreateUpdateStatus(IWorkItemDefinition workItemDefinition)
    {
        string sql =
            @"
                  UPDATE [jm_jobs]
                  SET
                    lastExecuteTime = @lastExecuteTime,
                    nextExecuteTime = @nextExecuteTime,
                    processTimeMs = @processTimeMs,
                    retryCount = @retryCount,
                    [Description] = @description,
                    status = @status
                  WHERE
                    Id = @id;

                   select @@ROWCOUNT;
                ";

        SqlCommand command = this.CreateCommand();
        command.CommandText = sql;
        command.Parameters.Add("@lastExecuteTime", System.Data.SqlDbType.DateTimeOffset).Value = SqlValue(workItemDefinition.LastExecuteTime);
        command.Parameters.Add("@nextExecuteTime", System.Data.SqlDbType.DateTimeOffset).Value = SqlValue(workItemDefinition.NextExecuteTime);
        command.Parameters.Add("@processTimeMs", System.Data.SqlDbType.BigInt).Value = SqlValue(workItemDefinition.ProcessTimeMs);
        command.Parameters.Add("@retryCount", System.Data.SqlDbType.Int).Value = SqlValue(workItemDefinition.RetryCount);
        command.Parameters.Add("@description", System.Data.SqlDbType.NVarChar).Value = SqlValue(workItemDefinition.Description)?.ToString().Crop(200, true);
        command.Parameters.Add("@status", System.Data.SqlDbType.Int).Value = SqlValue(workItemDefinition.Status);
        command.Parameters.Add("@id", System.Data.SqlDbType.BigInt).Value = SqlValue(workItemDefinition.Id);
        return command;
    }

    public virtual SqlCommand CreateClean(WorkItemStatus status, DateTimeOffset maxTimeUtc)
    {
        string sql =
            @"delete from [jm_jobs]
                where [Status] = @status and LastExecuteTime <= @lastExecuteTime;

                select @@ROWCOUNT;
                ";
        SqlCommand command = this.CreateCommand();
        command.CommandText = sql;
        command.Parameters.Add("@status", System.Data.SqlDbType.Int).Value = SqlValue(status);
        command.Parameters.Add("@lastExecuteTime", System.Data.SqlDbType.DateTimeOffset).Value = SqlValue(maxTimeUtc);
        return command;
    }

    public virtual SqlCommand CreatePeek(int recordCount, string poolName)
    {
        string sql =
            @"
                begin tran
                    select top(@tcount) Id
                    into #tmp_ids
                    from jm_jobs with(holdlock)
                    where [Status] = 10 and [Pool] = @pool and [NextExecuteTime] <= @nextExecuteTime

                    update jm_jobs set [status] = 14 /*Enqueuing*/ where Id in (select Id from #tmp_ids)

                    select * from jm_jobs
                    inner join #tmp_ids as tid on tid.Id = jm_jobs.Id
                commit
                ";

        SqlCommand command = this.CreateCommand();
        command.CommandText = sql;
        command.Parameters.Add("@tcount", System.Data.SqlDbType.Int).Value = SqlValue(recordCount);
        command.Parameters.Add("@pool", System.Data.SqlDbType.NVarChar).Value = SqlValue(poolName);
        command.Parameters.Add("@nextExecuteTime", System.Data.SqlDbType.DateTimeOffset).Value = SqlValue(JobManGlobals.Time.Now);
        return command;
    }

    public SqlCommand CreateMetrics()
    {
        string sql =
          @"
                select 'ItemCount' as [Caption], SUM(row_count) as [Count]  FROM sys.dm_db_partition_stats WHERE object_id=OBJECT_ID('jm_jobs') AND (index_id=0 or index_id=1)
                union
                select 'WaitingItemCount' as [Caption], count(*) as [Count] from [jm_jobs] as ItemCounts with(nolock) where [Status] = 10 /*WaitingProcess*/;
                ";

        SqlCommand command = this.CreateCommand();
        command.CommandText = sql;
        return command;
    }

    public SqlCommand CreateClaim(long id)
    {
        SqlCommand command = this.CreateCommand();
        command.CommandText = @"update jm_jobs set [Status] = 16 where Id = @id and [Status] = 10; select @@ROWCOUNT;";
        command.Parameters.Add("@id", System.Data.SqlDbType.BigInt).Value = id;
        return command;
    }

    public SqlCommand CreateRevertClaim(long id)
    {
        SqlCommand command = this.CreateCommand();
        command.CommandText = @"update jm_jobs set [Status] = 10 where Id = @id and [Status] = 16; select @@ROWCOUNT;";
        command.Parameters.Add("@id", System.Data.SqlDbType.BigInt).Value = id;
        return command;
    }

    public SqlCommand CreateRecoverInterrupted()
    {
        SqlCommand command = this.CreateCommand();
        command.CommandText = @"update jm_jobs set [Status] = 10 where [Status] in (14, 16, 20); select @@ROWCOUNT;";
        return command;
    }

    public SqlCommand CreateList(string poolName, WorkItemStatus? status, int skip, int take)
    {
        SqlCommand command = this.CreateCommand();
        command.CommandText =
            @"select * from [jm_jobs] with(nolock)
              where [Pool] = @pool
                and (@status is null or [Status] = @status)
              order by [Id] desc
              offset @skip rows fetch next @take rows only;";
        command.Parameters.Add("@pool", System.Data.SqlDbType.NVarChar).Value = SqlValue(poolName);
        command.Parameters.Add("@status", System.Data.SqlDbType.Int).Value = status.HasValue ? (object)(int)status.Value : Convert.DBNull;
        command.Parameters.Add("@skip", System.Data.SqlDbType.Int).Value = skip;
        command.Parameters.Add("@take", System.Data.SqlDbType.Int).Value = take;
        return command;
    }

    public SqlCommand CreateCount(string poolName, WorkItemStatus? status)
    {
        SqlCommand command = this.CreateCommand();
        command.CommandText =
            @"select count(*) from [jm_jobs] with(nolock)
              where [Pool] = @pool
                and (@status is null or [Status] = @status);";
        command.Parameters.Add("@pool", System.Data.SqlDbType.NVarChar).Value = SqlValue(poolName);
        command.Parameters.Add("@status", System.Data.SqlDbType.Int).Value = status.HasValue ? (object)(int)status.Value : Convert.DBNull;
        return command;
    }

    public SqlCommand CreateGet(long id)
    {
        SqlCommand command = this.CreateCommand();
        command.CommandText = @"select * from [jm_jobs] with(nolock) where [Id] = @id;";
        command.Parameters.Add("@id", System.Data.SqlDbType.BigInt).Value = id;
        return command;
    }

    public SqlCommand CreateCancelWaiting(long id, DateTimeOffset now)
    {
        SqlCommand command = this.CreateCommand();
        command.CommandText = @"update [jm_jobs] set [Status] = 99, [LastExecuteTime] = @now where [Id] = @id and [Status] = 10; select @@ROWCOUNT;";
        command.Parameters.Add("@id", System.Data.SqlDbType.BigInt).Value = id;
        command.Parameters.Add("@now", System.Data.SqlDbType.DateTimeOffset).Value = SqlValue(now);
        return command;
    }

    public SqlCommand CreateRequeue(long id, DateTimeOffset now)
    {
        SqlCommand command = this.CreateCommand();
        command.CommandText =
            @"update [jm_jobs]
              set [Status] = 10,
                  [NextExecuteTime] = @now,
                  [RetryCount] = 0,
                  [ProcessTimeMs] = 0,
                  [Description] = null
              where [Id] = @id and [Status] in (50, 99, 100);
              select @@ROWCOUNT;";
        command.Parameters.Add("@id", System.Data.SqlDbType.BigInt).Value = id;
        command.Parameters.Add("@now", System.Data.SqlDbType.DateTimeOffset).Value = SqlValue(now);
        return command;
    }
}
