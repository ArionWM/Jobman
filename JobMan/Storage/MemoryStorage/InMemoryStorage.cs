using Microsoft.Extensions.Logging;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;

namespace JobMan.Storage.MemoryStorage;

public class InMemoryStorage : IWorkItemStorage
{
    long _workItemIdSequence = 0;
    object _scheduleLock = new object();
    readonly ConcurrentDictionary<string, ConcurrentQueue<IWorkItemDefinition>> _poolQueues = new ConcurrentDictionary<string, ConcurrentQueue<IWorkItemDefinition>>();
    readonly ConcurrentDictionary<string, AutoResetEvent> _poolSignals = new ConcurrentDictionary<string, AutoResetEvent>();
    readonly ConcurrentDictionary<long, IWorkItemDefinition> _items = new ConcurrentDictionary<long, IWorkItemDefinition>();
    readonly ConcurrentDictionary<long, IWorkItemDefinition> _schedules = new ConcurrentDictionary<long, IWorkItemDefinition>();
    readonly object _directEnqueueLock = new object();

    internal ConcurrentDictionary<long, IWorkItemDefinition> Schedules => _schedules;
    internal ConcurrentDictionary<long, IWorkItemDefinition> Items => _items;
    protected HashSet<IWorkPool> _directEnqueueCheckRegisteredWps = new HashSet<IWorkPool>();

    protected ILogger logger;

    public InMemoryStorage(string connectionString = null)
    {
        this.logger = JobManGlobals.LoggerFactory?.CreateLogger<InMemoryStorage>();
    }

    string GetPoolKey(string poolName)
    {
        return string.IsNullOrWhiteSpace(poolName) ? WorkPoolOptions.POOL_DEFAULT : poolName;
    }

    ConcurrentQueue<IWorkItemDefinition> GetPoolQueue(string poolName)
    {
        return _poolQueues.GetOrAdd(this.GetPoolKey(poolName), _ => new ConcurrentQueue<IWorkItemDefinition>());
    }

    AutoResetEvent GetPoolSignal(string poolName)
    {
        return _poolSignals.GetOrAdd(this.GetPoolKey(poolName), _ => new AutoResetEvent(false));
    }

    void SignalPool(string poolName)
    {
        this.GetPoolSignal(poolName).Set();
    }

    public StorageMetrics GetMetrics()
    {
        StorageMetrics metrics = new StorageMetrics();
        int waiting = 0;
        foreach (ConcurrentQueue<IWorkItemDefinition> queue in _poolQueues.Values)
            waiting += queue.Count(itm => itm.Status == WorkItemStatus.WaitingProcess);
        metrics.WaitingItemCountOnStorate = waiting;
        metrics.WaitingItemCountOnBuffer = waiting;
        return metrics;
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
                    clone.Schedule = wid.Schedule == Guid.Empty ? Guid.NewGuid() : wid.Schedule;
                    this.Set(clone);
                    wid.LastExecuteTime = now;
                    wid.CalculateNextRun();
                    wid.Status = WorkItemStatus.WaitingProcess;
                }
            }
        }
    }

    protected long GetWorkItemId()
    {
        return Interlocked.Increment(ref _workItemIdSequence);
    }

    IWorkItemDefinition[] TakeDueItems(int count, string poolName)
    {
        List<IWorkItemDefinition> workItemDefinitions = new List<IWorkItemDefinition>();
        ConcurrentQueue<IWorkItemDefinition> queue = this.GetPoolQueue(poolName);
        DateTimeOffset now = JobManGlobals.Time.Now;
        List<IWorkItemDefinition> deferred = new List<IWorkItemDefinition>();

        while (workItemDefinitions.Count < count && queue.TryDequeue(out IWorkItemDefinition def))
        {
            if (def.Status != WorkItemStatus.WaitingProcess)
                continue;

            if (def.NextExecuteTime > now)
            {
                deferred.Add(def);
                continue;
            }

            def.Status = WorkItemStatus.Enqueued;
            workItemDefinitions.Add(def);
        }

        foreach (IWorkItemDefinition deferredItem in deferred)
            queue.Enqueue(deferredItem);

        return workItemDefinitions.ToArray();
    }

    public IWorkItemDefinition[] PeekOrWait(int count, string poolName, int waitTimeMs, CancellationToken cancellationToken)
    {
        if (count <= 0)
            count = 1;

        this.CheckSchedules(poolName);
        IWorkItemDefinition[] workItemDefinitions = this.TakeDueItems(count, poolName);
        if (workItemDefinitions.Length > 0 || waitTimeMs <= 0 || cancellationToken.IsCancellationRequested)
            return workItemDefinitions;

        int sliceMs = waitTimeMs < 250 ? waitTimeMs : 250;
        WaitHandle.WaitAny(new WaitHandle[] { this.GetPoolSignal(poolName), cancellationToken.WaitHandle }, sliceMs);
        this.CheckSchedules(poolName);
        return this.TakeDueItems(count, poolName);
    }

    protected bool DoItemAddedToStorage(IWorkItemDefinition workItemDefinition)
    {
        IWorkPool[] pools;
        lock (_directEnqueueLock)
            pools = _directEnqueueCheckRegisteredWps.ToArray();

        foreach (var workPool in pools)
        {
            if (workItemDefinition.Pool == workPool.Name && workPool.Status == WorkPoolStatus.Active)
            {
                bool taken = workPool.CanEnqueueDirect(workItemDefinition);
                return taken;
            }
        }

        return false;
    }

    public void Set(IWorkItemDefinition workItemDefinition)
    {
        if (workItemDefinition.Id == 0)
            workItemDefinition.Id = this.GetWorkItemId();

        switch (workItemDefinition.Type)
        {
            case WorkItemType.SingleRun:
                _items[workItemDefinition.Id] = workItemDefinition;
                bool due = workItemDefinition.NextExecuteTime <= JobManGlobals.Time.Now;
                if (workItemDefinition.Status == WorkItemStatus.WaitingProcess && due && this.DoItemAddedToStorage(workItemDefinition))
                {
                    workItemDefinition.Status = WorkItemStatus.Enqueued;
                }
                else if (workItemDefinition.Status == WorkItemStatus.WaitingProcess)
                {
                    this.GetPoolQueue(workItemDefinition.Pool).Enqueue(workItemDefinition);
                    this.SignalPool(workItemDefinition.Pool);
                }
                break;
            case WorkItemType.RecurrentRun:
                if (workItemDefinition.Schedule == Guid.Empty)
                    workItemDefinition.Schedule = Guid.NewGuid();
                _schedules.TryAdd(workItemDefinition.Id, workItemDefinition);
                break;
        }
    }

    public void UpdateStatus(IWorkItemDefinition workItemDefinition)
    {
        if (_items.TryGetValue(workItemDefinition.Id, out IWorkItemDefinition storedItem))
        {
            storedItem.Status = workItemDefinition.Status;
            storedItem.LastExecuteTime = workItemDefinition.LastExecuteTime;
            storedItem.NextExecuteTime = workItemDefinition.NextExecuteTime;
            storedItem.ProcessTimeMs = workItemDefinition.ProcessTimeMs;
            storedItem.RetryCount = workItemDefinition.RetryCount;
            storedItem.Description = workItemDefinition.Description;

            if (storedItem.Type == WorkItemType.SingleRun && storedItem.Status == WorkItemStatus.WaitingProcess)
            {
                this.GetPoolQueue(storedItem.Pool).Enqueue(storedItem);
                this.SignalPool(storedItem.Pool);
            }
        }

        switch (workItemDefinition.Type)
        {
            case WorkItemType.RecurrentRun:
                IWorkItemDefinition scheduleItem = _schedules.Get(workItemDefinition.Id, true);
                scheduleItem.Status = workItemDefinition.Status;
                scheduleItem.LastExecuteTime = workItemDefinition.LastExecuteTime;
                scheduleItem.NextExecuteTime = workItemDefinition.NextExecuteTime;
                scheduleItem.CalculateNextRun();

                switch (scheduleItem.Status)
                {
                    case WorkItemStatus.Completed:
                    case WorkItemStatus.Fail:
                        scheduleItem.Status = WorkItemStatus.WaitingProcess;
                        break;
                }
                break;
        }
    }

    public void RegisterDirectEnqueueCheck(IWorkPool workPool)
    {
        lock (_directEnqueueLock)
        {
            _directEnqueueCheckRegisteredWps.RemoveWhere(pool => pool.Name == workPool.Name);
            _directEnqueueCheckRegisteredWps.Add(workPool);
        }
    }

    public void RecoverInterruptedJobs()
    {
    }

    public bool TryClaimWaitingItem(long id)
    {
        if (!_items.TryGetValue(id, out IWorkItemDefinition item))
            return false;

        if (item.Status != WorkItemStatus.WaitingProcess)
            return false;

        item.Status = WorkItemStatus.Enqueued;
        return true;
    }

    public void Dispose()
    {
    }

    internal void ClearAll()
    {
        foreach (ConcurrentQueue<IWorkItemDefinition> queue in _poolQueues.Values)
        {
            while (queue.TryDequeue(out _))
            {
            }
        }
        _items.Clear();
        _schedules.Clear();
    }

    public void Clean()
    {
        TimeSpan completedRetention = JobManGlobals.WorkServerOptions?.CompletedJobRetention ?? TimeSpan.FromDays(1);
        TimeSpan failedRetention = JobManGlobals.WorkServerOptions?.FailedJobRetention ?? TimeSpan.FromDays(7);
        DateTimeOffset now = JobManGlobals.Time.Now;

        foreach (IWorkItemDefinition item in _items.Values.ToArray())
        {
            bool expiredCompleted = item.Status == WorkItemStatus.Completed && item.LastExecuteTime <= now - completedRetention;
            bool expiredFailed = item.Status == WorkItemStatus.Fail && item.LastExecuteTime <= now - failedRetention;
            if (expiredCompleted || expiredFailed)
                _items.TryRemove(item.Id, out _);
        }
    }
}
