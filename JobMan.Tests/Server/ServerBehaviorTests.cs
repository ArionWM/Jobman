using JobMan.Storage.MemoryStorage;
using JobMan.Tests.Helpers;
using JobMan.Tests.Mock;
using System.Collections.Concurrent;

namespace JobMan.Tests.Server;

#pragma warning disable xUnit1013
public class ServerBehaviorTests
{
    static readonly ConcurrentBag<string> Invoked = new ConcurrentBag<string>();
    static int argumentValue;

    public static void RecordJob()
    {
        Invoked.Add(nameof(RecordJob));
    }

    public static void RecordArgumentJob(int value)
    {
        argumentValue = value;
        Invoked.Add(nameof(RecordArgumentJob));
    }

    public static void DelayedRecordJob()
    {
        Invoked.Add(nameof(DelayedRecordJob));
    }

    public static void PoolMailJob()
    {
        Invoked.Add(nameof(PoolMailJob));
    }

    [JobMan("Mailing")]
    public static void AttributedMailJob()
    {
        Invoked.Add(nameof(AttributedMailJob));
    }

    public ServerBehaviorTests()
    {
        while (Invoked.TryTake(out _))
        {
        }
        argumentValue = 0;
        TestGlobals.Reset();
    }

    [Fact]
    public async Task Enqueue_RunsJobAndStoresCompletedStatus()
    {
        using TestServerHost host = TestServerHost.Create();
        await host.Server.StartAsync(CancellationToken.None);
        host.Server.Enqueue(() => RecordArgumentJob(42));
        TestWait.Until(() => Invoked.Contains(nameof(RecordArgumentJob)));
        Assert.Equal(42, argumentValue);
        IWorkItemDefinition item = host.Storage.Items.Values.Single(entry => entry.Data.MethodName == nameof(RecordArgumentJob));
        TestWait.Until(() => host.Storage.Get(item.Id).Status == WorkItemStatus.Completed);
        Assert.True(host.Storage.Get(item.Id).ProcessTimeMs >= 0);
        Assert.True(host.Storage.Get(item.Id).RetryCount >= 1);
    }

    [Fact]
    public async Task Enqueue_WithDelay_WaitsUntilClockPassesDueTime()
    {
        TestTimeResolver clock = new TestTimeResolver(DateTimeOffset.UtcNow);
        using TestServerHost host = TestServerHost.Create(opt =>
        {
            opt.AddPool(WorkPoolOptions.POOL_DEFAULT, pool =>
            {
                pool.IdlePeriod = TimeSpan.FromMilliseconds(50);
                pool.ThreadCount = 1;
            });
            opt.UseInMemoryStorage();
        });
        JobManGlobals.Time = clock;
        await host.Server.StartAsync(CancellationToken.None);
        host.Server.Enqueue(() => DelayedRecordJob(), TimeSpan.FromMinutes(5));
        await Task.Delay(200);
        Assert.DoesNotContain(nameof(DelayedRecordJob), Invoked);
        clock.Advance(TimeSpan.FromMinutes(6));
        TestWait.Until(() => Invoked.Contains(nameof(DelayedRecordJob)), 4000);
    }

    [Fact]
    public async Task Enqueue_UnknownPool_Throws()
    {
        using TestServerHost host = TestServerHost.Create();
        await host.Server.StartAsync(CancellationToken.None);
        Assert.ThrowsAny<Exception>(() => host.Server.Enqueue("MissingPool", () => RecordJob()));
    }

    [Fact]
    public async Task StartAndStop_RejectInvalidTransitions()
    {
        using TestServerHost host = TestServerHost.Create();
        await host.Server.StartAsync(CancellationToken.None);
        await Assert.ThrowsAsync<InvalidOperationException>(() => host.Server.StartAsync(CancellationToken.None));
        await host.Server.StopAsync(CancellationToken.None);
        Assert.Equal(WorkServerStatus.Stopped, host.Server.Status);
        await Assert.ThrowsAsync<InvalidOperationException>(() => host.Server.StopAsync(CancellationToken.None));
    }

    [Fact]
    public async Task StartAndStop_WithMultiplePools_ReachesStopped()
    {
        using TestServerHost host = TestServerHost.Create(opt =>
        {
            opt.AddPool("Low", pool => pool.ThreadCount = 2);
            opt.AddPool("Lowest", pool => pool.ThreadCount = 2);
            opt.AddPool("Indexing", pool => pool.ThreadCount = 1);
            opt.AddPool("Signals", pool => pool.ThreadCount = 2);
            opt.AddPool("Mailing", pool => pool.ThreadCount = 1);
            opt.UseInMemoryStorage();
        });
        await host.Server.StartAsync(CancellationToken.None);
        Assert.Equal(6, host.Server.Pools.Length);
        Assert.Equal(WorkServerStatus.Active, host.Server.Status);
        await host.Server.StopAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(15));
        Assert.Equal(WorkServerStatus.Stopped, host.Server.Status);
        Assert.All(host.Server.Pools, pool => Assert.Equal(WorkPoolStatus.Stopped, pool.Status));
        await host.Server.StartAsync(CancellationToken.None);
        Assert.Equal(WorkServerStatus.Active, host.Server.Status);
        await host.Server.StopAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(15));
        Assert.Equal(WorkServerStatus.Stopped, host.Server.Status);
    }

    [Fact]
    public async Task Stop_WithIdleWorkersOnEmptyQueue_ReachesStopped()
    {
        using TestServerHost host = TestServerHost.Create(opt =>
        {
            opt.AddPool(WorkPoolOptions.POOL_DEFAULT, pool => pool.ThreadCount = 1);
            opt.UseInMemoryStorage();
        });
        await host.Server.StartAsync(CancellationToken.None);
        IWorkPool pool = host.Server.Pools.Single(entry => entry.Name == WorkPoolOptions.POOL_DEFAULT);
        TestWait.Until(() => pool.Workers.Any(worker => worker.Status == WorkerStatus.Idle));
        await host.Server.StopAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(WorkServerStatus.Stopped, host.Server.Status);
        Assert.Equal(WorkPoolStatus.Stopped, pool.Status);
    }

    [Fact]
    public async Task Start_AfterStop_RunsNewJob()
    {
        using TestServerHost host = TestServerHost.Create();
        await host.Server.StartAsync(CancellationToken.None);
        host.Server.Enqueue(() => RecordJob());
        TestWait.Until(() => Invoked.Contains(nameof(RecordJob)));
        await host.Server.StopAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(WorkServerStatus.Stopped, host.Server.Status);
        while (Invoked.TryTake(out _))
        {
        }
        await host.Server.StartAsync(CancellationToken.None);
        host.Server.Enqueue(() => RecordJob());
        TestWait.Until(() => Invoked.Contains(nameof(RecordJob)));
        Assert.Equal(WorkServerStatus.Active, host.Server.Status);
    }

    [Fact]
    public async Task DirectEnqueue_IsTakenByIdleWorker()
    {
        using TestServerHost host = TestServerHost.Create(opt =>
        {
            opt.AddPool(WorkPoolOptions.POOL_DEFAULT, pool =>
            {
                pool.ThreadCount = 1;
                pool.IdlePeriod = TimeSpan.FromSeconds(30);
            });
            opt.UseInMemoryStorage();
        });
        await host.Server.StartAsync(CancellationToken.None);
        IWorkPool pool = host.Server.Pools.Single(entry => entry.Name == WorkPoolOptions.POOL_DEFAULT);
        TestWait.Until(() => pool.Workers.Any(worker => worker.Status == WorkerStatus.Idle));
        host.Server.Enqueue(() => RecordJob());
        TestWait.Until(() => Invoked.Contains(nameof(RecordJob)), 2000);
        IWorkItemDefinition item = host.Storage.Items.Values.Single(entry => entry.Data.MethodName == nameof(RecordJob));
        TestWait.Until(() => host.Storage.Get(item.Id).Status == WorkItemStatus.Completed);
    }

    [Fact]
    public async Task Stop_ReturnsBufferedItemsToWaiting()
    {
        using TestServerHost host = TestServerHost.Create(opt =>
        {
            opt.AddPool(WorkPoolOptions.POOL_DEFAULT, pool =>
            {
                pool.ThreadCount = 0;
                pool.PreProcessBufferLenght = 4;
            });
            opt.UseInMemoryStorage();
        });
        await host.Server.StartAsync(CancellationToken.None);
        host.Server.Enqueue(() => RecordJob());
        IWorkPool pool = host.Server.Pools.Single(entry => entry.Name == WorkPoolOptions.POOL_DEFAULT);
        TestWait.Until(() => pool.PreProcessBufferCount > 0);
        await host.Server.StopAsync(CancellationToken.None);
        Assert.Equal(0, pool.PreProcessBufferCount);
        IWorkItemDefinition item = host.Storage.Items.Values.Single(entry => entry.Data.MethodName == nameof(RecordJob));
        Assert.Equal(WorkItemStatus.WaitingProcess, item.Status);
        Assert.DoesNotContain(nameof(RecordJob), Invoked);
    }

    [Fact]
    public async Task JobManAttribute_RoutesJobToNamedPool()
    {
        using TestServerHost host = TestServerHost.Create(opt =>
        {
            opt.AddPool("Mailing", pool => pool.ThreadCount = 1);
            opt.UseInMemoryStorage();
        });
        await host.Server.StartAsync(CancellationToken.None);
        host.Server.Enqueue(() => AttributedMailJob());
        TestWait.Until(() => Invoked.Contains(nameof(AttributedMailJob)));
        IWorkItemDefinition item = host.Server.Pools.SelectMany(pool => pool.Options.Storage.List(pool.Name, null, 0, 50)).Single(entry => entry.Data.MethodName == nameof(AttributedMailJob));
        Assert.Equal("Mailing", item.Pool);
    }

    [Fact]
    public async Task FailureRetryCountZero_LeavesJobFailed()
    {
        using TestServerHost host = TestServerHost.Create(opt =>
        {
            opt.DefaultPolicy.FailureRetryCount = 0;
        });
        await host.Server.StartAsync(CancellationToken.None);
        host.Server.Enqueue(() => CorrectnessTests.FailingJob());
        TestWait.Until(() => host.Storage.Items.Values.Any(item => item.Data?.MethodName == nameof(CorrectnessTests.FailingJob) && item.Status == WorkItemStatus.Fail));
        IWorkItemDefinition item = host.Storage.Items.Values.Single(entry => entry.Data?.MethodName == nameof(CorrectnessTests.FailingJob));
        Assert.Equal(1, item.RetryCount);
        Assert.Equal(WorkItemStatus.Fail, item.Status);
    }

    [Fact]
    public async Task SuccessfulFilter_ReceivesPreAndPostExecute()
    {
        RecordingFilter filter = new RecordingFilter();
        using TestServerHost host = TestServerHost.Create(opt =>
        {
            opt.DefaultPolicy.FailureRetryCount = 0;
            opt.JobExecutionFilter.Add(filter);
        });
        await host.Server.StartAsync(CancellationToken.None);
        host.Server.Enqueue(() => RecordJob());
        TestWait.Until(() => filter.PreCount > 0 && filter.PostCount > 0);
        Assert.Equal(1, filter.PreCount);
        Assert.Equal(1, filter.PostCount);
        Assert.Equal(0, filter.FailCount);
    }

    class RecordingFilter : IJobExecutionFilter
    {
        public int Index { get; set; } = 50;
        public int PreCount;
        public int PostCount;
        public int FailCount;
        public void PreExecute(IWorker worker, IWorkItem item) => Interlocked.Increment(ref this.PreCount);
        public void PostExecute(IWorker worker, IWorkItem item) => Interlocked.Increment(ref this.PostCount);
        public void Failure(IWorker worker, IWorkItem item, Exception ex, int retryCount, ref JobExecutionFilterFailureResult filterFailureResult) => Interlocked.Increment(ref this.FailCount);
    }
}
#pragma warning restore xUnit1013
