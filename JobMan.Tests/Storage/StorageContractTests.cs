using JobMan.Tests.Helpers;
using JobMan.Tests.Mock;

namespace JobMan.Tests.Storage;

public abstract class StorageContractTests : IDisposable
{
    protected abstract IWorkItemStorage Storage { get; }
    protected abstract bool IsAvailable { get; }
    protected abstract string UnavailableReason { get; }
    protected abstract bool SupportsInterruptedRecovery { get; }
    protected abstract void ClearStorage();

    protected void RequireStorage()
    {
        Skip.IfNot(this.IsAvailable, this.UnavailableReason);
        TestGlobals.Reset();
        this.ClearStorage();
    }

    protected IWorkItemDefinition CreateJob(string poolName = WorkPoolOptions.POOL_DEFAULT, TimeSpan? delay = null)
    {
        if (delay.HasValue)
            return JobManGlobals.WorkServerOptions.WorkItemDefinitionFactory.Create(() => StorageTestJobs.SampleJob(), delay.Value, poolName);
        return JobManGlobals.WorkServerOptions.WorkItemDefinitionFactory.Create(() => StorageTestJobs.SampleJob(), poolName: poolName);
    }

    protected IWorkItemDefinition[] Peek(string poolName, int count = 10, int waitTimeMs = 0)
    {
        using CancellationTokenSource cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        return this.Storage.PeekOrWait(count, poolName, waitTimeMs, cancellation.Token);
    }

    [SkippableFact]
    public void SetGetListCount_FiltersByPoolAndStatus()
    {
        this.RequireStorage();
        IWorkItemDefinition poolA = this.CreateJob("PoolA");
        IWorkItemDefinition poolB = this.CreateJob("PoolB");
        this.Storage.Set(poolA);
        this.Storage.Set(poolB);
        Assert.True(poolA.Id > 0);
        Assert.Equal(poolA.Id, this.Storage.Get(poolA.Id).Id);
        Assert.Null(this.Storage.Get(long.MaxValue));
        IWorkItemDefinition[] listed = this.Storage.List("PoolA", null, 0, 50);
        Assert.Single(listed);
        Assert.Equal(poolA.Id, listed[0].Id);
        Assert.Equal(1, this.Storage.Count("PoolA", null));
        Assert.Equal(1, this.Storage.Count("PoolA", WorkItemStatus.WaitingProcess));
        Assert.Equal(0, this.Storage.Count("PoolA", WorkItemStatus.Completed));
    }

    [SkippableFact]
    public void List_AppliesSkipTakeAndDescendingId()
    {
        this.RequireStorage();
        IWorkItemDefinition first = this.CreateJob();
        IWorkItemDefinition second = this.CreateJob();
        IWorkItemDefinition third = this.CreateJob();
        this.Storage.Set(first);
        this.Storage.Set(second);
        this.Storage.Set(third);
        IWorkItemDefinition[] page = this.Storage.List(WorkPoolOptions.POOL_DEFAULT, null, 1, 1);
        Assert.Single(page);
        Assert.Equal(second.Id, page[0].Id);
        IWorkItemDefinition[] clamped = this.Storage.List(WorkPoolOptions.POOL_DEFAULT, null, -5, 0);
        Assert.Equal(3, clamped.Length);
        Assert.Equal(third.Id, clamped[0].Id);
    }

    [SkippableFact]
    public void PeekOrWait_TakesOnlyDueItemsFromRequestedPool()
    {
        this.RequireStorage();
        TestTimeResolver clock = new TestTimeResolver(DateTimeOffset.UtcNow);
        JobManGlobals.Time = clock;
        IWorkItemDefinition due = this.CreateJob("PoolA");
        IWorkItemDefinition other = this.CreateJob("PoolB");
        IWorkItemDefinition delayed = this.CreateJob("PoolA", TimeSpan.FromMinutes(10));
        this.Storage.Set(due);
        this.Storage.Set(other);
        this.Storage.Set(delayed);
        IWorkItemDefinition[] peeked = this.Peek("PoolA");
        Assert.Single(peeked);
        Assert.Equal(due.Id, peeked[0].Id);
        Assert.NotEqual(WorkItemStatus.WaitingProcess, peeked[0].Status);
        Assert.Empty(this.Peek("PoolA"));
        clock.Advance(TimeSpan.FromMinutes(11));
        IWorkItemDefinition[] delayedPeek = this.Peek("PoolA");
        Assert.Single(delayedPeek);
        Assert.Equal(delayed.Id, delayedPeek[0].Id);
    }

    [SkippableFact]
    public void PeekOrWait_HonorsCount()
    {
        this.RequireStorage();
        this.Storage.Set(this.CreateJob());
        this.Storage.Set(this.CreateJob());
        this.Storage.Set(this.CreateJob());
        IWorkItemDefinition[] peeked = this.Peek(WorkPoolOptions.POOL_DEFAULT, 2);
        Assert.Equal(2, peeked.Length);
        Assert.Single(this.Peek(WorkPoolOptions.POOL_DEFAULT, 2));
    }

    [SkippableFact]
    public void TryClaimWaitingItem_SucceedsOnce()
    {
        this.RequireStorage();
        IWorkItemDefinition item = this.CreateJob();
        this.Storage.Set(item);
        Assert.True(this.Storage.TryClaimWaitingItem(item.Id));
        Assert.Equal(WorkItemStatus.Enqueued, this.Storage.Get(item.Id).Status);
        Assert.False(this.Storage.TryClaimWaitingItem(item.Id));
        Assert.False(this.Storage.TryClaimWaitingItem(long.MaxValue));
    }

    [SkippableFact]
    public void TryCancelWaiting_AcceptsWaitingAndRejectsClaimed()
    {
        this.RequireStorage();
        IWorkItemDefinition waiting = this.CreateJob();
        this.Storage.Set(waiting);
        Assert.True(this.Storage.TryCancelWaiting(waiting.Id));
        Assert.Equal(WorkItemStatus.Canceled, this.Storage.Get(waiting.Id).Status);
        Assert.False(this.Storage.TryCancelWaiting(waiting.Id));

        IWorkItemDefinition claimed = this.CreateJob();
        this.Storage.Set(claimed);
        Assert.True(this.Storage.TryClaimWaitingItem(claimed.Id));
        Assert.False(this.Storage.TryCancelWaiting(claimed.Id));
    }

    [SkippableFact]
    public void TryRequeue_AcceptsTerminalStatesAndKeepsId()
    {
        this.RequireStorage();
        IWorkItemDefinition completed = this.CreateJob();
        this.Storage.Set(completed);
        completed.Status = WorkItemStatus.Completed;
        completed.LastExecuteTime = JobManGlobals.Time.Now;
        completed.RetryCount = 4;
        completed.ProcessTimeMs = 20;
        completed.Description = "done";
        this.Storage.UpdateStatus(completed);
        Assert.True(this.Storage.TryRequeue(completed.Id));
        IWorkItemDefinition requeued = this.Storage.Get(completed.Id);
        Assert.Equal(completed.Id, requeued.Id);
        Assert.Equal(WorkItemStatus.WaitingProcess, requeued.Status);
        Assert.Equal(0, requeued.RetryCount);
        Assert.Equal(0, requeued.ProcessTimeMs);
        Assert.True(string.IsNullOrEmpty(requeued.Description));
        Assert.False(this.Storage.TryRequeue(completed.Id));

        IWorkItemDefinition failed = this.CreateJob();
        this.Storage.Set(failed);
        failed.Status = WorkItemStatus.Fail;
        failed.LastExecuteTime = JobManGlobals.Time.Now;
        this.Storage.UpdateStatus(failed);
        Assert.True(this.Storage.TryRequeue(failed.Id));

        IWorkItemDefinition canceled = this.CreateJob();
        this.Storage.Set(canceled);
        Assert.True(this.Storage.TryCancelWaiting(canceled.Id));
        Assert.True(this.Storage.TryRequeue(canceled.Id));
    }

    [SkippableFact]
    public void Clean_RemovesExpiredCompletedFailedAndCanceled()
    {
        this.RequireStorage();
        TestTimeResolver clock = new TestTimeResolver(DateTimeOffset.UtcNow);
        JobManGlobals.Time = clock;
        JobManGlobals.WorkServerOptions.CompletedJobRetention = TimeSpan.FromMinutes(1);
        JobManGlobals.WorkServerOptions.FailedJobRetention = TimeSpan.FromMinutes(1);

        IWorkItemDefinition completed = this.CreateJob();
        this.Storage.Set(completed);
        completed.Status = WorkItemStatus.Completed;
        completed.LastExecuteTime = clock.Now.AddMinutes(-5);
        this.Storage.UpdateStatus(completed);

        IWorkItemDefinition failed = this.CreateJob();
        this.Storage.Set(failed);
        failed.Status = WorkItemStatus.Fail;
        failed.LastExecuteTime = clock.Now.AddMinutes(-5);
        this.Storage.UpdateStatus(failed);

        IWorkItemDefinition canceled = this.CreateJob();
        this.Storage.Set(canceled);
        Assert.True(this.Storage.TryCancelWaiting(canceled.Id));
        IWorkItemDefinition canceledStored = this.Storage.Get(canceled.Id);
        canceledStored.LastExecuteTime = clock.Now.AddMinutes(-5);
        this.Storage.UpdateStatus(canceledStored);

        IWorkItemDefinition waiting = this.CreateJob();
        this.Storage.Set(waiting);

        this.Storage.Clean();
        Assert.Null(this.Storage.Get(completed.Id));
        Assert.Null(this.Storage.Get(failed.Id));
        Assert.Null(this.Storage.Get(canceled.Id));
        Assert.NotNull(this.Storage.Get(waiting.Id));
    }

    [SkippableFact]
    public void RecurrentRun_PeekCreatesSingleRunCloneWithoutConsumingSchedule()
    {
        this.RequireStorage();
        TestTimeResolver clock = new TestTimeResolver(DateTimeOffset.UtcNow);
        JobManGlobals.Time = clock;
        IWorkItemDefinition schedule = JobManGlobals.WorkServerOptions.WorkItemDefinitionFactory.Create(() => StorageTestJobs.SampleJob(), cronExpression: "*/1 * * * *", poolName: "PoolA");
        schedule.NextExecuteTime = clock.Now.AddMinutes(-1);
        this.Storage.Set(schedule);
        IWorkItemDefinition[] first = this.Peek("PoolA");
        Assert.Single(first);
        Assert.Equal(WorkItemType.SingleRun, first[0].Type);
        Assert.NotEqual(schedule.Id, first[0].Id);
        Assert.Empty(this.Peek("PoolA"));
        Assert.Empty(this.Peek("PoolB"));
    }

    [SkippableFact]
    public void ConcurrentPeek_DoesNotDeliverSameItemTwice()
    {
        this.RequireStorage();
        IWorkItemDefinition item = this.CreateJob();
        this.Storage.Set(item);
        IWorkItemDefinition[] first = null;
        IWorkItemDefinition[] second = null;
        Parallel.Invoke(
            () => first = this.Peek(WorkPoolOptions.POOL_DEFAULT, 1),
            () => second = this.Peek(WorkPoolOptions.POOL_DEFAULT, 1));
        int delivered = (first?.Length ?? 0) + (second?.Length ?? 0);
        Assert.Equal(1, delivered);
        long[] ids = (first ?? Array.Empty<IWorkItemDefinition>()).Concat(second ?? Array.Empty<IWorkItemDefinition>()).Select(entry => entry.Id).ToArray();
        Assert.Single(ids.Distinct());
    }

    [SkippableFact]
    public void RecoverInterruptedJobs_MatchesStorageCapability()
    {
        this.RequireStorage();
        IWorkItemDefinition item = this.CreateJob();
        this.Storage.Set(item);
        item.Status = WorkItemStatus.Processing;
        this.Storage.UpdateStatus(item);
        this.Storage.RecoverInterruptedJobs();
        WorkItemStatus status = this.Storage.Get(item.Id).Status;
        if (this.SupportsInterruptedRecovery)
            Assert.Equal(WorkItemStatus.WaitingProcess, status);
        else
            Assert.Equal(WorkItemStatus.Processing, status);
    }

    public virtual void Dispose()
    {
        TestGlobals.Reset();
    }
}
