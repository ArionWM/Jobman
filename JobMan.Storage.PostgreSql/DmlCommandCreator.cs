using Npgsql;
using NpgsqlTypes;
using System;

namespace JobMan.Storage.PostgreSql;

internal class PostgreDmlCommandCreator : IPostgreDmlCommandCreator
{
    protected readonly NpgsqlConnection connection;
    protected readonly NpgsqlTransaction transaction;

    public PostgreDmlCommandCreator(NpgsqlConnection connection)
    {
        this.connection = connection;
    }

    public PostgreDmlCommandCreator(NpgsqlConnection connection, NpgsqlTransaction transaction) : this(connection)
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

    public NpgsqlCommand CreateCommand()
    {
        NpgsqlCommand command = connection.CreateCommand();
        command.Transaction = this.transaction;
        return command;
    }

    public virtual NpgsqlCommand CreateInsert(IWorkItemDefinition workItemDefinition)
    {
        string sql =
            @"INSERT INTO public.jm_jobs
                    (Type
                    ,Schedule
                    ,Pool
                    ,Cron
                    ,LastExecuteTime
                    ,NextExecuteTime
                    ,Status
                    ,Data
                    ,Tag)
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
                    ,@tag)
                RETURNING Id;
                ";

        NpgsqlCommand command = this.CreateCommand();
        command.CommandText = sql;
        command.Parameters.Add("@type", NpgsqlDbType.Integer).Value = (int)workItemDefinition.Type;
        command.Parameters.Add("@schedule", NpgsqlDbType.Uuid).Value = SqlValue(workItemDefinition.Schedule);
        command.Parameters.Add("@pool", NpgsqlDbType.Varchar).Value = SqlValue(workItemDefinition.Pool);
        command.Parameters.Add("@cron", NpgsqlDbType.Varchar).Value = SqlValue(workItemDefinition.Cron);
        command.Parameters.Add("@lastExecuteTime", NpgsqlDbType.TimestampTz).Value = SqlValue(workItemDefinition.LastExecuteTime);
        command.Parameters.Add("@nextExecuteTime", NpgsqlDbType.TimestampTz).Value = SqlValue(workItemDefinition.NextExecuteTime);
        command.Parameters.Add("@status", NpgsqlDbType.Integer).Value = (int)workItemDefinition.Status;

        string dataJson = JobManGlobals.WorkServerOptions.WorkItemDefinitionSerializer.ToJson(workItemDefinition.Data);
        command.Parameters.Add("@data", NpgsqlDbType.Text).Value = SqlValue(dataJson);
        command.Parameters.Add("@tag", NpgsqlDbType.Varchar).Value = SqlValue(workItemDefinition.Tag);
        return command;
    }

    public virtual NpgsqlCommand CreateUpdateStatus(IWorkItemDefinition workItemDefinition)
    {
        string sql =
            @"
                  UPDATE public.jm_jobs
                  SET
                    lastExecuteTime = @lastExecuteTime,
                    nextExecuteTime = @nextExecuteTime,
                    processTimeMs = @processTimeMs,
                    retryCount = @retryCount,
                    Description = @description,
                    status = @status
                  WHERE
                    Id = @id;
                ";

        NpgsqlCommand command = this.CreateCommand();
        command.CommandText = sql;
        command.Parameters.Add("@lastExecuteTime", NpgsqlDbType.TimestampTz).Value = SqlValue(workItemDefinition.LastExecuteTime);
        command.Parameters.Add("@nextExecuteTime", NpgsqlDbType.TimestampTz).Value = SqlValue(workItemDefinition.NextExecuteTime);
        command.Parameters.Add("@processTimeMs", NpgsqlDbType.Bigint).Value = SqlValue(workItemDefinition.ProcessTimeMs);
        command.Parameters.Add("@retryCount", NpgsqlDbType.Integer).Value = SqlValue(workItemDefinition.RetryCount);
        command.Parameters.Add("@description", NpgsqlDbType.Text).Value = SqlValue(workItemDefinition.Description)?.ToString().Crop(200, true);
        command.Parameters.Add("@status", NpgsqlDbType.Integer).Value = (int)workItemDefinition.Status;
        command.Parameters.Add("@id", NpgsqlDbType.Bigint).Value = workItemDefinition.Id;
        return command;
    }

    public virtual NpgsqlCommand CreateClean(WorkItemStatus status, DateTimeOffset maxTimeUtc)
    {
        string sql =
            @"delete from public.jm_jobs
                where Status = @status and LastExecuteTime <= @lastExecuteTime;
                ";
        NpgsqlCommand command = this.CreateCommand();
        command.CommandText = sql;
        command.Parameters.Add("@status", NpgsqlDbType.Integer).Value = (int)status;
        command.Parameters.Add("@lastExecuteTime", NpgsqlDbType.TimestampTz).Value = SqlValue(maxTimeUtc);
        return command;
    }

    public virtual NpgsqlCommand CreatePeek(int recordCount, string poolName)
    {
        string sql =
            @"
begin transaction;

DROP TABLE IF EXISTS tmp_jm_ids;
CREATE TEMP TABLE tmp_jm_ids
as
select  Id
from jm_jobs
where Status = 10 and Pool = @pool and NextExecuteTime <= @nextExecuteTime
limit @tcount
FOR UPDATE;

update jm_jobs set status = 14 /*Enqueuing*/ where Id in (select Id from tmp_jm_ids);

select * from jm_jobs
    inner join tmp_jm_ids as tid on tid.Id = jm_jobs.Id;

DROP TABLE IF EXISTS tmp_jm_ids;
commit transaction;
                ";

        NpgsqlCommand command = this.CreateCommand();
        command.CommandText = sql;
        command.Parameters.Add("@tcount", NpgsqlDbType.Integer).Value = recordCount;
        command.Parameters.Add("@pool", NpgsqlDbType.Varchar).Value = SqlValue(poolName);
        command.Parameters.Add("@nextExecuteTime", NpgsqlDbType.TimestampTz).Value = SqlValue(JobManGlobals.Time.Now);
        return command;
    }

    public NpgsqlCommand CreateMetrics()
    {
        string sql =
          @"
                select 'ItemCount' as Caption,
                    case
                        when coalesce(c.reltuples, -1) < 0 then (select count(*) from public.jm_jobs)
                        else c.reltuples::bigint
                    end as Count
                from pg_class c
                where c.oid = 'public.jm_jobs'::regclass
                union
                select 'WaitingItemCount' as Caption, count(*) as Count from public.jm_jobs as ItemCounts where Status = 10 /*WaitingProcess*/;
                ";

        NpgsqlCommand command = this.CreateCommand();
        command.CommandText = sql;
        return command;
    }

    public NpgsqlCommand CreateClaim(long id)
    {
        NpgsqlCommand command = this.CreateCommand();
        command.CommandText = @"update public.jm_jobs set Status = 16 where Id = @id and Status = 10; ";
        command.Parameters.Add("@id", NpgsqlDbType.Bigint).Value = id;
        return command;
    }

    public NpgsqlCommand CreateRevertClaim(long id)
    {
        NpgsqlCommand command = this.CreateCommand();
        command.CommandText = @"update public.jm_jobs set Status = 10 where Id = @id and Status = 16; ";
        command.Parameters.Add("@id", NpgsqlDbType.Bigint).Value = id;
        return command;
    }

    public NpgsqlCommand CreateRecoverInterrupted()
    {
        NpgsqlCommand command = this.CreateCommand();
        command.CommandText = @"update public.jm_jobs set Status = 10 where Status in (14, 16, 20); ";
        return command;
    }

    public NpgsqlCommand CreateList(string poolName, WorkItemStatus? status, int skip, int take)
    {
        NpgsqlCommand command = this.CreateCommand();
        command.CommandText =
            @"select * from public.jm_jobs
              where Pool = @pool
                and (@status is null or Status = @status)
              order by Id desc
              limit @take offset @skip;";
        command.Parameters.Add("@pool", NpgsqlDbType.Varchar).Value = SqlValue(poolName);
        command.Parameters.Add("@status", NpgsqlDbType.Integer).Value = status.HasValue ? (object)(int)status.Value : Convert.DBNull;
        command.Parameters.Add("@skip", NpgsqlDbType.Integer).Value = skip;
        command.Parameters.Add("@take", NpgsqlDbType.Integer).Value = take;
        return command;
    }

    public NpgsqlCommand CreateCount(string poolName, WorkItemStatus? status)
    {
        NpgsqlCommand command = this.CreateCommand();
        command.CommandText =
            @"select count(*) from public.jm_jobs
              where Pool = @pool
                and (@status is null or Status = @status);";
        command.Parameters.Add("@pool", NpgsqlDbType.Varchar).Value = SqlValue(poolName);
        command.Parameters.Add("@status", NpgsqlDbType.Integer).Value = status.HasValue ? (object)(int)status.Value : Convert.DBNull;
        return command;
    }

    public NpgsqlCommand CreateGet(long id)
    {
        NpgsqlCommand command = this.CreateCommand();
        command.CommandText = @"select * from public.jm_jobs where Id = @id;";
        command.Parameters.Add("@id", NpgsqlDbType.Bigint).Value = id;
        return command;
    }

    public NpgsqlCommand CreateCancelWaiting(long id, DateTimeOffset now)
    {
        NpgsqlCommand command = this.CreateCommand();
        command.CommandText = @"update public.jm_jobs set Status = 99, LastExecuteTime = @now where Id = @id and Status = 10;";
        command.Parameters.Add("@id", NpgsqlDbType.Bigint).Value = id;
        command.Parameters.Add("@now", NpgsqlDbType.TimestampTz).Value = SqlValue(now);
        return command;
    }

    public NpgsqlCommand CreateRequeue(long id, DateTimeOffset now)
    {
        NpgsqlCommand command = this.CreateCommand();
        command.CommandText =
            @"update public.jm_jobs
              set Status = 10,
                  NextExecuteTime = @now,
                  RetryCount = 0,
                  ProcessTimeMs = 0,
                  Description = null
              where Id = @id and Status in (50, 99, 100);";
        command.Parameters.Add("@id", NpgsqlDbType.Bigint).Value = id;
        command.Parameters.Add("@now", NpgsqlDbType.TimestampTz).Value = SqlValue(now);
        return command;
    }
}
