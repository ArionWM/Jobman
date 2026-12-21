using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Data;
using System.Linq;

namespace JobMan.Storage.SqlServer;

internal class SqlServerNativeStorage : IWorkItemStorage
{
    private bool disposedValue;
    readonly string _connectionString;
    readonly ConcurrentDictionary<Guid, IWorkItemDefinition> _schedules = new ConcurrentDictionary<Guid, IWorkItemDefinition>();
    readonly object _scheduleLock = new object();
    readonly object _directEnqueueLock = new object();
    internal ConcurrentDictionary<Guid, IWorkItemDefinition> Schedules => _schedules;
    protected HashSet<IWorkPool> _directEnqueueCheckRegisteredWps = new HashSet<IWorkPool>();
    protected ILogger logger;

    public SqlServerNativeStorage(string connectionString)
    {
        this.logger = JobManGlobals.LoggerFactory.CreateLogger<SqlServerNativeStorage>();
        SqlConnectionStringBuilder builder = new SqlConnectionStringBuilder(connectionString);
        this._connectionString = builder.ToString();
        this.CheckTables();
    }

    SqlConnection OpenConnection()
    {
        SqlConnection connection = new SqlConnection(this._connectionString);
        connection.Open();
        return connection;
    }

    private void CheckTables()
    {
        this.logger.LogInformation($"SqlServerNativeStorage; checking schema");
        using (SqlConnection connection = this.OpenConnection())
        {
            DmlCommandCreator creator = new DmlCommandCreator(connection);
            string sql = Properties.Resources.SchemaSQLServer;
            string[] parts = sql.Split("GO;");
            foreach (var sqlpart in parts)
            {
                if (string.IsNullOrWhiteSpace(sqlpart))
                    continue;
                using (SqlCommand command = creator.CreateCommand())
                {
                    command.CommandText = sqlpart;
                    command.ExecuteNonQuery();
                }
            }

            try
            {
                using (SqlCommand command = creator.CreateCommand())
                {
                    command.CommandText = Properties.Resources.AdditionalIndex01SQL;
                    command.ExecuteNonQuery();
                }
            }
            catch
            {
            }

            try
            {
                using (SqlCommand command = creator.CreateCommand())
                {
                    command.CommandText = Properties.Resources.Update01Sql;
                    command.ExecuteNonQuery();
                }
            }
            catch
            {
            }

            using (SqlCommand command = creator.CreateCommand())
            {
                command.CommandText = Properties.Resources.Update02DateTimeOffsetSql;
                command.ExecuteNonQuery();
            }
        }
    }

    protected void CheckSchedules(string poolName)
    {
        lock (_scheduleLock)
        {
            DateTimeOffset now = JobManGlobals.Time.Now;
            IWorkItemDefinition[] definitions = _schedules.Values.ToArray();
            foreach (IWorkItemDefinition wid in definitions)
            {
                if (wid.Pool != poolName)
                    continue;

                if (wid.Status == WorkItemStatus.WaitingProcess && wid.NextExecuteTime <= now)
                {
                    IWorkItemDefinition clone = wid.Clone();
                    clone.Id = 0;
                    clone.Type = WorkItemType.SingleRun;
                    clone.Status = WorkItemStatus.WaitingProcess;
                    this.Set(clone);
                    wid.CalculateNextRun();
                }
            }
        }
    }

    public void Clean()
    {
        this.logger.LogInformation($"SqlServerNativeStorage; clean");
        TimeSpan completedRetention = JobManGlobals.WorkServerOptions?.CompletedJobRetention ?? TimeSpan.FromDays(1);
        TimeSpan failedRetention = JobManGlobals.WorkServerOptions?.FailedJobRetention ?? TimeSpan.FromDays(7);
        DateTimeOffset now = JobManGlobals.Time.Now;

        using (SqlConnection connection = this.OpenConnection())
        {
            DmlCommandCreator creator = new DmlCommandCreator(connection);
            using (var completedCommand = creator.CreateClean(WorkItemStatus.Completed, now - completedRetention))
                completedCommand.ExecuteScalar();
            using (var canceledCommand = creator.CreateClean(WorkItemStatus.Canceled, now - completedRetention))
                canceledCommand.ExecuteScalar();
            using (var failedCommand = creator.CreateClean(WorkItemStatus.Fail, now - failedRetention))
                failedCommand.ExecuteScalar();
        }
    }

    public StorageMetrics GetMetrics()
    {
        StorageMetrics metrics = new StorageMetrics();
        using (SqlConnection connection = this.OpenConnection())
        using (var sqlCommand = new DmlCommandCreator(connection).CreateMetrics())
        using (SqlDataReader reader = sqlCommand.ExecuteReader())
        {
            while (reader.Read())
            {
                string caption = reader.GetField<string>("Caption");
                long count = Convert.ToInt64(reader.GetValue(reader.GetOrdinal("Count")));
                metrics[caption] = Convert.ToInt32(count);
            }
        }

        metrics.TotalItemCount = (int)metrics.Get("ItemCount");
        metrics.WaitingItemCountOnStorate = (int)metrics.Get("WaitingItemCount");
        return metrics;
    }

    public IWorkItemDefinition[] PeekOrWait(int count, string poolName, int waitTimeMs, CancellationToken cancellationToken)
    {
        if (count <= 0)
            count = 1;
        if (waitTimeMs < 500)
            waitTimeMs = 500;

        List<IWorkItemDefinition> definitions = new List<IWorkItemDefinition>();
        do
        {
            this.CheckSchedules(poolName);
            using (SqlConnection connection = this.OpenConnection())
            using (var sqlCommand = new DmlCommandCreator(connection).CreatePeek(count, poolName))
            using (SqlDataReader reader = sqlCommand.ExecuteReader())
            {
                definitions.AddRange(reader.MapToWorkItemDefinitions(this, logger));
            }

            if (definitions.Count == 0)
                cancellationToken.WaitHandle.WaitOne(waitTimeMs);
        }
        while (definitions.Count == 0 && !cancellationToken.IsCancellationRequested);

        return definitions.ToArray();
    }

    protected IWorkPool FindPool(string poolName)
    {
        IWorkPool[] pools;
        lock (_directEnqueueLock)
            pools = _directEnqueueCheckRegisteredWps.ToArray();
        return pools.FirstOrDefault(workPool => workPool.Name == poolName && workPool.Status == WorkPoolStatus.Active);
    }

    public bool TryClaimWaitingItem(long id)
    {
        using (SqlConnection connection = this.OpenConnection())
        using (var command = new DmlCommandCreator(connection).CreateClaim(id))
        {
            object value = command.ExecuteScalar();
            return Convert.ToInt32(value) > 0;
        }
    }

    void RevertClaim(long id)
    {
        using (SqlConnection connection = this.OpenConnection())
        using (var command = new DmlCommandCreator(connection).CreateRevertClaim(id))
            command.ExecuteScalar();
    }

    public void Set(IWorkItemDefinition workItemDefinition)
    {
        switch (workItemDefinition.Type)
        {
            case WorkItemType.SingleRun:
                workItemDefinition.Status = workItemDefinition.Status == 0 ? WorkItemStatus.WaitingProcess : workItemDefinition.Status;
                if (workItemDefinition.Status != WorkItemStatus.WaitingProcess)
                    workItemDefinition.Status = WorkItemStatus.WaitingProcess;

                using (SqlConnection connection = this.OpenConnection())
                using (var sqlCommand = new DmlCommandCreator(connection).CreateInsert(workItemDefinition))
                {
                    object value = sqlCommand.ExecuteScalar();
                    workItemDefinition.Id = Convert.ToInt64(value);
                }

                bool due = workItemDefinition.NextExecuteTime <= JobManGlobals.Time.Now;
                IWorkPool workPool = this.FindPool(workItemDefinition.Pool);
                if (due && workPool != null && this.TryClaimWaitingItem(workItemDefinition.Id))
                {
                    if (!workPool.CanEnqueueDirect(workItemDefinition))
                        this.RevertClaim(workItemDefinition.Id);
                }
                break;
            case WorkItemType.RecurrentRun:
                workItemDefinition.Schedule = Guid.NewGuid();
                _schedules.TryAdd(workItemDefinition.Schedule, workItemDefinition);
                break;
        }
    }

    public void UpdateStatus(IWorkItemDefinition workItemDefinition)
    {
        using (SqlConnection connection = this.OpenConnection())
        using (var sqlCommand = new DmlCommandCreator(connection).CreateUpdateStatus(workItemDefinition))
            sqlCommand.ExecuteScalar();

        switch (workItemDefinition.Type)
        {
            case WorkItemType.RecurrentRun:
                if (string.IsNullOrWhiteSpace(workItemDefinition.Cron))
                {
                    switch (workItemDefinition.Status)
                    {
                        case WorkItemStatus.Fail:
                        case WorkItemStatus.Completed:
                            IWorkItemDefinition scheduleItem = _schedules.Get(workItemDefinition.Schedule);
                            if (scheduleItem != null)
                            {
                                scheduleItem.LastExecuteTime = workItemDefinition.LastExecuteTime;
                                scheduleItem.CalculateNextRun();
                                scheduleItem.Status = WorkItemStatus.WaitingProcess;
                            }
                            break;
                    }
                }
                break;
        }
    }

    public void RecoverInterruptedJobs()
    {
        using (SqlConnection connection = this.OpenConnection())
        using (var command = new DmlCommandCreator(connection).CreateRecoverInterrupted())
            command.ExecuteScalar();
    }

    public void RegisterDirectEnqueueCheck(IWorkPool workPool)
    {
        lock (_directEnqueueLock)
        {
            _directEnqueueCheckRegisteredWps.RemoveWhere(pool => pool.Name == workPool.Name);
            _directEnqueueCheckRegisteredWps.Add(workPool);
        }
    }

    public IWorkItemDefinition[] List(string poolName, WorkItemStatus? status, int skip, int take)
    {
        StorageExtensions.NormalizeListRange(ref skip, ref take);
        using (SqlConnection connection = this.OpenConnection())
        using (var command = new DmlCommandCreator(connection).CreateList(poolName, status, skip, take))
        using (SqlDataReader reader = command.ExecuteReader())
            return reader.MapToWorkItemDefinitionsReadOnly(this.logger);
    }

    public int Count(string poolName, WorkItemStatus? status)
    {
        using (SqlConnection connection = this.OpenConnection())
        using (var command = new DmlCommandCreator(connection).CreateCount(poolName, status))
        {
            object value = command.ExecuteScalar();
            return Convert.ToInt32(value);
        }
    }

    public IWorkItemDefinition Get(long id)
    {
        using (SqlConnection connection = this.OpenConnection())
        using (var command = new DmlCommandCreator(connection).CreateGet(id))
        using (SqlDataReader reader = command.ExecuteReader())
        {
            IWorkItemDefinition[] items = reader.MapToWorkItemDefinitionsReadOnly(this.logger);
            return items.Length == 0 ? null : items[0];
        }
    }

    public bool TryCancelWaiting(long id)
    {
        using (SqlConnection connection = this.OpenConnection())
        using (var command = new DmlCommandCreator(connection).CreateCancelWaiting(id, JobManGlobals.Time.Now))
        {
            object value = command.ExecuteScalar();
            return Convert.ToInt32(value) > 0;
        }
    }

    public bool TryRequeue(long id)
    {
        using (SqlConnection connection = this.OpenConnection())
        using (var command = new DmlCommandCreator(connection).CreateRequeue(id, JobManGlobals.Time.Now))
        {
            object value = command.ExecuteScalar();
            return Convert.ToInt32(value) > 0;
        }
    }

    internal void ExecuteNonQuery(string sql)
    {
        using (SqlConnection connection = this.OpenConnection())
        using (SqlCommand command = connection.CreateCommand())
        {
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }
    }

    protected virtual void Dispose(bool disposing)
    {
        disposedValue = true;
    }

    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }
}
