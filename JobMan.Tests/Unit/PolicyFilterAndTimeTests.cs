using JobMan.Factories;
using JobMan.Policies;
using JobMan.Tests.Helpers;
using JobMan.Tests.Mock;

namespace JobMan.Tests.Unit;

#pragma warning disable xUnit1013
public class PolicyFilterAndTimeTests : IDisposable
{
    public PolicyFilterAndTimeTests()
    {
        TestGlobals.Reset();
    }

    public void Dispose()
    {
        TestGlobals.Reset();
    }

    [Theory]
    [InlineData(1, 3, true)]
    [InlineData(3, 3, false)]
    [InlineData(1, 0, false)]
    public void Policy_Failure_SetsRetryFromCount(int retryCount, int failureRetryCount, bool expectedRetry)
    {
        DefaultPolicyExecutor executor = new DefaultPolicyExecutor();
        FakeWorker worker = CreateWorker(failureRetryCount, new int[] { 250 });
        JobExecutionFilterFailureResult result = new JobExecutionFilterFailureResult();
        executor.Failure(worker, worker.Item, new InvalidOperationException("x"), retryCount, ref result);
        Assert.Equal(expectedRetry, result.ReTry);
    }

    [Fact]
    public void Policy_Failure_DoesNotOverrideHandledResult()
    {
        DefaultPolicyExecutor executor = new DefaultPolicyExecutor();
        FakeWorker worker = CreateWorker(3, new int[] { 250 });
        JobExecutionFilterFailureResult result = new JobExecutionFilterFailureResult { Handled = true, ReTry = false };
        executor.Failure(worker, worker.Item, new InvalidOperationException("x"), 1, ref result);
        Assert.False(result.ReTry);
    }

    [Fact]
    public void Policy_ExecuteFailurePolicy_UsesConfiguredWaitAndLastSlot()
    {
        TestTimeResolver clock = new TestTimeResolver(new DateTimeOffset(2026, 12, 21, 10, 0, 0, TimeSpan.Zero));
        JobManGlobals.Time = clock;
        DefaultPolicyExecutor executor = new DefaultPolicyExecutor();
        FakeWorker worker = CreateWorker(5, new int[] { 100, 400 });
        worker.Item.Definition.RetryCount = 1;
        executor.ExecuteFailurePolicy(worker, worker.Item, new InvalidOperationException("x"), 1, new JobExecutionFilterFailureResult { ReTry = true });
        Assert.Equal(WorkItemStatus.WaitingProcess, worker.Item.Definition.Status);
        Assert.Equal(clock.Now.AddMilliseconds(100), worker.Item.Definition.NextExecuteTime);

        worker.Item.Definition.RetryCount = 4;
        executor.ExecuteFailurePolicy(worker, worker.Item, new InvalidOperationException("x"), 4, new JobExecutionFilterFailureResult { ReTry = true });
        Assert.Equal(clock.Now.AddMilliseconds(400), worker.Item.Definition.NextExecuteTime);
    }

    [Fact]
    public void Policy_ExecuteFailurePolicy_UsesDefaultDelayWhenWaitTimesMissing()
    {
        TestTimeResolver clock = new TestTimeResolver(new DateTimeOffset(2026, 12, 21, 10, 0, 0, TimeSpan.Zero));
        JobManGlobals.Time = clock;
        DefaultPolicyExecutor executor = new DefaultPolicyExecutor();
        FakeWorker worker = CreateWorker(3, null);
        worker.Item.Definition.RetryCount = 1;
        executor.ExecuteFailurePolicy(worker, worker.Item, new InvalidOperationException("x"), 1, new JobExecutionFilterFailureResult { ReTry = true });
        Assert.Equal(clock.Now.AddMilliseconds(100), worker.Item.Definition.NextExecuteTime);
    }

    [Fact]
    public void FilterManager_InvokesFiltersInIndexOrder()
    {
        JobFilterManager manager = new JobFilterManager();
        List<string> order = new List<string>();
        manager.Add(new RecordingFilter(20, "second", order));
        manager.Add(new RecordingFilter(10, "first", order));
        FakeWorker worker = CreateWorker(1, null);
        manager.PreExecute(worker, worker.Item);
        manager.PostExecute(worker, worker.Item);
        manager.Failure(worker, worker.Item, new InvalidOperationException("x"), 1);
        Assert.Equal(new[] { "first-pre", "second-pre", "first-post", "second-post", "first-fail", "second-fail" }, order);
    }

    [Fact]
    public void FilterManager_AddAndRemove_AllowsConcurrentCalls()
    {
        JobFilterManager manager = new JobFilterManager();
        RecordingFilter[] filters = Enumerable.Range(0, 32).Select(index => new RecordingFilter(index, "filter" + index, new List<string>())).ToArray();
        Parallel.ForEach(filters, filter => manager.Add(filter));
        Assert.Equal(32, manager.GetFilters().Length);
        Parallel.ForEach(filters, filter => manager.Remove(filter));
        Assert.Empty(manager.GetFilters());
    }

    [Fact]
    public void TimeResolver_ReturnsNextCronOccurrenceInUtc()
    {
        DefaultTimeResolver resolver = new DefaultTimeResolver();
        DateTimeOffset start = new DateTimeOffset(2026, 12, 21, 10, 15, 0, TimeSpan.Zero);
        DateTimeOffset next = resolver.GetNextOccurrence("0 11 * * *", start);
        Assert.Equal(new DateTimeOffset(2026, 12, 21, 11, 0, 0, TimeSpan.Zero), next);
    }

    [Fact]
    public void CalculateNextRun_RequiresRecurrentCron()
    {
        IWorkItemDefinition single = JobManGlobals.WorkServerOptions.WorkItemDefinitionFactory.Create(() => PolicyJob());
        Assert.Throws<InvalidOperationException>(() => single.CalculateNextRun());
        IWorkItemDefinition recurrent = JobManGlobals.WorkServerOptions.WorkItemDefinitionFactory.Create(() => PolicyJob(), cronExpression: "*/5 * * * *");
        recurrent.LastExecuteTime = JobManGlobals.Time.Now;
        DateTimeOffset previous = recurrent.NextExecuteTime;
        recurrent.CalculateNextRun();
        Assert.True(recurrent.NextExecuteTime >= previous);
    }

    public static void PolicyJob()
    {
    }

    static FakeWorker CreateWorker(int failureRetryCount, int[] waitTimes)
    {
        WorkPoolOptions options = new WorkPoolOptions
        {
            Name = "Default",
            ExecutionPolicy = new ExecutionPolicy
            {
                FailureRetryCount = failureRetryCount,
                FailureRetryWaitTimes = waitTimes
            }
        };
        FakeStorage storage = new FakeStorage();
        FakePool pool = new FakePool { Options = options, Storage = storage };
        IWorkItemDefinition definition = JobManGlobals.WorkServerOptions.WorkItemDefinitionFactory.Create(() => PolicyJob());
        FakeWorkItem item = new FakeWorkItem { Definition = definition };
        return new FakeWorker { WorkPool = pool, Item = item };
    }

    class RecordingFilter : IJobExecutionFilter
    {
        readonly string name;
        readonly List<string> order;
        public int Index { get; set; }

        public RecordingFilter(int index, string name, List<string> order)
        {
            this.Index = index;
            this.name = name;
            this.order = order;
        }

        public void PreExecute(IWorker worker, IWorkItem item) => this.order.Add(this.name + "-pre");
        public void PostExecute(IWorker worker, IWorkItem item) => this.order.Add(this.name + "-post");
        public void Failure(IWorker worker, IWorkItem item, Exception ex, int retryCount, ref JobExecutionFilterFailureResult filterFailureResult) => this.order.Add(this.name + "-fail");
    }

    class FakeWorker : IWorker
    {
        public Guid Id { get; } = Guid.NewGuid();
        public bool IsDisposing => false;
        public Thread Thread => null;
        public IWorkPool WorkPool { get; set; }
        public WorkerStatus Status => WorkerStatus.Idle;
        public FakeWorkItem Item { get; set; }
        public void Start() { }
        public Task StopAsync() => Task.CompletedTask;
        public Task DisposeAsync() => Task.CompletedTask;
        public void Dispose() { }
    }

    class FakePool : IWorkPool
    {
        public string Name => this.Options?.Name;
        public int EnabledWorkerCount => 0;
        public int PreProcessBufferCount => 0;
        public IWorkPoolOptions Options { get; set; }
        public IEnumerable<IWorker> Workers => Array.Empty<IWorker>();
        public WorkPoolStatus Status => WorkPoolStatus.Active;
        public WorkPoolMetrics Metrics { get; } = new WorkPoolMetrics("Default");
        public Exception LastError => null;
        public FakeStorage Storage { get; set; }
        public event Action<IWorkPool> MetricsUpdated;
        public Task StartAsync() => Task.CompletedTask;
        public Task StopAsync() => Task.CompletedTask;
        public IWorkItem GetWorkItemOrWait(CancellationToken cancellationToken) => null;
        public void UpdateStatus(IWorkItem workItem) => this.Storage.UpdateStatus(workItem.Definition);
        public void EnqueueDirect(IWorkItem item) { }
        public bool CanEnqueueDirect(IWorkItemDefinition item) => false;
        public void Dispose() { }
    }

    class FakeWorkItem : IWorkItem
    {
        public IJob Job => null;
        public IWorkItemDefinition Definition { get; set; }
        public IWorkItemStorage Storage => null;
    }

    class FakeStorage : IWorkItemStorage
    {
        public StorageMetrics GetMetrics() => new StorageMetrics();
        public IWorkItemDefinition[] PeekOrWait(int count, string poolName, int waitTimeMs, CancellationToken cancellationToken) => Array.Empty<IWorkItemDefinition>();
        public void Set(IWorkItemDefinition workItemDefinition) { }
        public void UpdateStatus(IWorkItemDefinition workItemDefinition) { }
        public void Clean() { }
        public void RecoverInterruptedJobs() { }
        public bool TryClaimWaitingItem(long id) => false;
        public IWorkItemDefinition[] List(string poolName, WorkItemStatus? status, int skip, int take) => Array.Empty<IWorkItemDefinition>();
        public int Count(string poolName, WorkItemStatus? status) => 0;
        public IWorkItemDefinition Get(long id) => null;
        public bool TryCancelWaiting(long id) => false;
        public bool TryRequeue(long id) => false;
        public void RegisterDirectEnqueueCheck(IWorkPool workPool) { }
        public void Dispose() { }
    }
}
#pragma warning restore xUnit1013
