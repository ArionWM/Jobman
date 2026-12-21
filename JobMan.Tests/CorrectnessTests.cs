using JobMan.Factories;
using JobMan.Storage.MemoryStorage;
using JobMan.Tests.Mock;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System.Collections.Concurrent;
using System.Data;

namespace JobMan.Tests
{
    public class CorrectnessTests
    {
        static ConcurrentBag<string> _invoked = new ConcurrentBag<string>();

        public static void PoolAJob()
        {
            _invoked.Add("PoolA");
        }

        public static void PoolBJob()
        {
            _invoked.Add("PoolB");
        }

        public static void SlowJob()
        {
            Thread.Sleep(1500);
        }

        public static void FailingJob()
        {
            throw new InvalidOperationException("fail");
        }

        static WorkServer CreateServer(Action<IWorkServerOptions> configure = null)
        {
            ServiceCollection services = new ServiceCollection();
            services.AddSingleton<ILoggerFactory, NullLoggerFactory>();
            services.AddJobMan(opt =>
            {
                opt.DelayedStart = false;
                opt.CleanJobsScheduleCron = null;
                opt.UseInMemoryStorage();
                configure?.Invoke(opt);
            });
            ServiceProvider provider = services.BuildServiceProvider();
            WorkServer server = provider.GetRequiredService<IWorkServer>() as WorkServer;
            JobManGlobals.Time = new DefaultTimeResolver();
            InMemoryStorage storage = server.Pools[0].Options.Storage as InMemoryStorage;
            storage?.ClearAll();
            return server;
        }

        [Fact]
        public void MemoryStorage_DoesNotMixPools()
        {
            JobManGlobals.WorkServerOptions = new WorkServerOptions();
            JobManGlobals.Time = new DefaultTimeResolver();
            JobManGlobals.LoggerFactory = NullLoggerFactory.Instance;

            InMemoryStorage storage = new InMemoryStorage();
            storage.ClearAll();

            IWorkItemDefinition poolA = JobManGlobals.WorkServerOptions.WorkItemDefinitionFactory.Create(() => PoolAJob(), poolName: "PoolA");
            IWorkItemDefinition poolB = JobManGlobals.WorkServerOptions.WorkItemDefinitionFactory.Create(() => PoolBJob(), poolName: "PoolB");
            storage.Set(poolA);
            storage.Set(poolB);

            IWorkItemDefinition[] peeked = storage.PeekOrWait(10, "PoolA", 10, CancellationToken.None);
            Assert.Single(peeked);
            Assert.Equal("PoolA", peeked[0].Pool);
            Assert.Equal(nameof(PoolAJob), peeked[0].Data.MethodName);
        }

        [Fact]
        public void MemoryStorage_ScheduleCloneDoesNotRequeueOriginal()
        {
            JobManGlobals.WorkServerOptions = new WorkServerOptions();
            JobManGlobals.Time = new TestTimeResolver(DateTimeOffset.UtcNow);
            JobManGlobals.LoggerFactory = NullLoggerFactory.Instance;

            InMemoryStorage storage = new InMemoryStorage();
            storage.ClearAll();

            IWorkItemDefinition schedule = JobManGlobals.WorkServerOptions.WorkItemDefinitionFactory.Create(() => PoolAJob(), cronExpression: "*/1 * * * *", poolName: "Default");
            schedule.NextExecuteTime = JobManGlobals.Time.Now.AddMinutes(-1);
            storage.Set(schedule);

            IWorkItemDefinition[] first = storage.PeekOrWait(10, "Default", 10, CancellationToken.None);
            Assert.Single(first);
            Assert.Equal(WorkItemType.SingleRun, first[0].Type);
            Assert.NotEqual(schedule.Id, first[0].Id);

            IWorkItemDefinition[] second = storage.PeekOrWait(10, "Default", 10, CancellationToken.None);
            Assert.Empty(second);
            Assert.Equal(WorkItemStatus.WaitingProcess, schedule.Status);
            JobManGlobals.Time = new DefaultTimeResolver();
        }

        [Fact]
        public void Server_StopThenStart_RunsJobsAgain()
        {
            _invoked = new ConcurrentBag<string>();
            WorkServer server = CreateServer();
            server.StartAsync(CancellationToken.None).Wait();
            server.Enqueue(() => PoolAJob());
            Thread.Sleep(1500);
            Assert.Contains("PoolA", _invoked);

            server.StopAsync(CancellationToken.None).Wait();
            Assert.Equal(WorkServerStatus.Stopped, server.Status);

            server.StartAsync(CancellationToken.None).Wait();
            Assert.Equal(WorkServerStatus.Active, server.Status);
            server.Enqueue(() => PoolBJob());
            Thread.Sleep(1500);
            Assert.Contains("PoolB", _invoked);
            server.StopAsync(CancellationToken.None).Wait();
        }

        [Fact]
        public void DelayedStart_Cancellation_DoesNotActivate()
        {
            WorkServer server = CreateServer(opt =>
            {
                opt.DelayedStart = true;
                opt.DelayedStartMilliseconds = 5000;
            });

            using CancellationTokenSource cts = new CancellationTokenSource(200);
            Assert.ThrowsAny<OperationCanceledException>(() => server.StartAsync(cts.Token).GetAwaiter().GetResult());
            Assert.NotEqual(WorkServerStatus.Active, server.Status);
        }

        [Fact]
        public void FailedJob_IsRetriedAfterConfiguredWait()
        {
            WorkServer server = CreateServer(opt =>
            {
                opt.DefaultPolicy.FailureRetryCount = 2;
                opt.DefaultPolicy.FailureRetryWaitTimes = new int[] { 400 };
            });
            server.StartAsync(CancellationToken.None).Wait();

            DateTimeOffset started = DateTimeOffset.UtcNow;
            server.Enqueue(() => FailingJob());
            Thread.Sleep(2500);

            InMemoryStorage storage = server.Pools[0].Options.Storage as InMemoryStorage;
            IWorkItemDefinition item = storage.Items.Values.FirstOrDefault(itm => itm.Data?.MethodName == nameof(FailingJob));
            Assert.NotNull(item);
            Assert.Equal(2, item.RetryCount);
            Assert.True(DateTimeOffset.UtcNow - started >= TimeSpan.FromMilliseconds(400));
            server.StopAsync(CancellationToken.None).Wait();
        }

        [Fact]
        public void ExecutionTimeout_MarksFailWithoutAbortingThread()
        {
            WorkServer server = CreateServer(opt =>
            {
                opt.DefaultPolicy.ExecutionTimeout = TimeSpan.FromMilliseconds(200);
                opt.DefaultPolicy.FailureRetryCount = 1;
            });
            server.StartAsync(CancellationToken.None).Wait();
            server.Enqueue(() => SlowJob());
            Thread.Sleep(2500);

            InMemoryStorage storage = server.Pools[0].Options.Storage as InMemoryStorage;
            IWorkItemDefinition item = storage.Items.Values.FirstOrDefault(itm => itm.Data?.MethodName == nameof(SlowJob));
            Assert.NotNull(item);
            Assert.Equal(WorkItemStatus.Fail, item.Status);
            Assert.Equal("ExecutionTimeout", item.Description);
            server.StopAsync(CancellationToken.None).Wait();
        }

        [Fact]
        public void PreExecuteFailure_DoesNotThrowSecondaryNullReference()
        {
            WorkServer server = CreateServer(opt =>
            {
                opt.JobExecutionFilter.Add(new ThrowingPreExecuteFilter());
                opt.DefaultPolicy.FailureRetryCount = 1;
            });
            server.StartAsync(CancellationToken.None).Wait();
            server.Enqueue(() => PoolAJob());
            Thread.Sleep(1500);

            InMemoryStorage storage = server.Pools[0].Options.Storage as InMemoryStorage;
            IWorkItemDefinition item = storage.Items.Values.FirstOrDefault(itm => itm.Data?.MethodName == nameof(PoolAJob));
            Assert.NotNull(item);
            Assert.Equal(WorkItemStatus.Fail, item.Status);
            server.StopAsync(CancellationToken.None).Wait();
        }

        [Fact]
        public void Buffer_DoesNotExceedConfiguredLengthUnderConcurrentEnqueue()
        {
            WorkServer server = CreateServer(opt =>
            {
                opt.AddPool(WorkPoolOptions.POOL_DEFAULT, pool =>
                {
                    pool.ThreadCount = 0;
                    pool.PreProcessBufferLenght = 2;
                });
                opt.UseInMemoryStorage();
            });
            IWorkPool pool = server.Pools.First(p => p.Name == WorkPoolOptions.POOL_DEFAULT);
            server.StartAsync(CancellationToken.None).Wait();

            int accepted = 0;
            Parallel.For(0, 20, _ =>
            {
                IWorkItemDefinition def = server.Options.WorkItemDefinitionFactory.Create(() => SlowJob());
                if (pool.CanEnqueueDirect(def))
                    Interlocked.Increment(ref accepted);
            });

            Assert.Equal(2, accepted);
            server.StopAsync(CancellationToken.None).Wait();
        }

        [Fact]
        public void ReaderMap_IncludesPoolScheduleAndDescription()
        {
            JobManGlobals.WorkServerOptions = new WorkServerOptions();
            JobManGlobals.Time = new DefaultTimeResolver();
            DataTable table = new DataTable();
            table.Columns.Add("Id", typeof(long));
            table.Columns.Add("Schedule", typeof(Guid));
            table.Columns.Add("Type", typeof(int));
            table.Columns.Add("Pool", typeof(string));
            table.Columns.Add("Cron", typeof(string));
            table.Columns.Add("Tag", typeof(string));
            table.Columns.Add("LastExecuteTime", typeof(DateTimeOffset));
            table.Columns.Add("NextExecuteTime", typeof(DateTimeOffset));
            table.Columns.Add("Status", typeof(int));
            table.Columns.Add("ProcessTimeMs", typeof(long));
            table.Columns.Add("RetryCount", typeof(int));
            table.Columns.Add("Description", typeof(string));
            table.Columns.Add("Data", typeof(string));

            Guid schedule = Guid.NewGuid();
            table.Rows.Add(7L, schedule, 10, "Mailing", null, "tag1", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, 10, 0L, 1, "desc", null);

            using DataTableReader reader = table.CreateDataReader();
            Assert.True(reader.Read());
            IWorkItemDefinition mapped = reader.MapToWorkItemDefinition();
            Assert.Equal("Mailing", mapped.Pool);
            Assert.Equal(schedule, mapped.Schedule);
            Assert.Equal("desc", mapped.Description);
            Assert.Equal("tag1", mapped.Tag);
        }

        [Fact]
        public void MemoryStorage_RecoverInterruptedJobsIsNoOp()
        {
            JobManGlobals.WorkServerOptions = new WorkServerOptions();
            JobManGlobals.Time = new DefaultTimeResolver();
            JobManGlobals.LoggerFactory = NullLoggerFactory.Instance;
            InMemoryStorage storage = new InMemoryStorage();
            storage.ClearAll();
            IWorkItemDefinition item = JobManGlobals.WorkServerOptions.WorkItemDefinitionFactory.Create(() => PoolAJob());
            storage.Set(item);
            item.Status = WorkItemStatus.Processing;
            storage.UpdateStatus(item);
            storage.RecoverInterruptedJobs();
            Assert.Equal(WorkItemStatus.Processing, storage.Items[item.Id].Status);
        }

        [Fact]
        public void DirectEnqueue_PersistsItemBeforeRun()
        {
            WorkServer server = CreateServer();
            _invoked = new ConcurrentBag<string>();
            server.StartAsync(CancellationToken.None).Wait();
            server.Enqueue(() => PoolAJob());
            InMemoryStorage storage = server.Pools[0].Options.Storage as InMemoryStorage;
            Assert.NotEmpty(storage.Items);
            Thread.Sleep(1500);
            Assert.Contains("PoolA", _invoked);
            server.StopAsync(CancellationToken.None).Wait();
        }

        [Fact]
        public void MemoryStorage_SchedulePeekDoesNotTakeOtherPool()
        {
            JobManGlobals.WorkServerOptions = new WorkServerOptions();
            JobManGlobals.Time = new TestTimeResolver(DateTimeOffset.UtcNow);
            JobManGlobals.LoggerFactory = NullLoggerFactory.Instance;
            InMemoryStorage storage = new InMemoryStorage();
            storage.ClearAll();
            IWorkItemDefinition scheduleA = JobManGlobals.WorkServerOptions.WorkItemDefinitionFactory.Create(() => PoolAJob(), cronExpression: "*/1 * * * *", poolName: "PoolA");
            IWorkItemDefinition scheduleB = JobManGlobals.WorkServerOptions.WorkItemDefinitionFactory.Create(() => PoolBJob(), cronExpression: "*/1 * * * *", poolName: "PoolB");
            scheduleA.NextExecuteTime = JobManGlobals.Time.Now.AddMinutes(-1);
            scheduleB.NextExecuteTime = JobManGlobals.Time.Now.AddMinutes(-1);
            storage.Set(scheduleA);
            storage.Set(scheduleB);
            IWorkItemDefinition[] peeked = storage.PeekOrWait(10, "PoolA", 10, CancellationToken.None);
            Assert.Single(peeked);
            Assert.Equal("PoolA", peeked[0].Pool);
            Assert.Equal(nameof(PoolAJob), peeked[0].Data.MethodName);
            JobManGlobals.Time = new DefaultTimeResolver();
        }

        [Fact]
        public void FailureRetryWaitTimes_UsesConfiguredDelay()
        {
            WorkServer server = CreateServer(opt =>
            {
                opt.DefaultPolicy.FailureRetryCount = 2;
                opt.DefaultPolicy.FailureRetryWaitTimes = new int[] { 1000 };
            });
            server.StartAsync(CancellationToken.None).Wait();
            DateTimeOffset started = DateTimeOffset.UtcNow;
            server.Enqueue(() => FailingJob());
            Thread.Sleep(1800);
            InMemoryStorage storage = server.Pools[0].Options.Storage as InMemoryStorage;
            IWorkItemDefinition item = storage.Items.Values.FirstOrDefault(itm => itm.Data?.MethodName == nameof(FailingJob));
            Assert.NotNull(item);
            Assert.Equal(2, item.RetryCount);
            Assert.True(DateTimeOffset.UtcNow - started >= TimeSpan.FromMilliseconds(1000));
            server.StopAsync(CancellationToken.None).Wait();
        }

        [Fact]
        public void FailureRetryWaitTimes_NullUsesDefaultDelay()
        {
            WorkServer server = CreateServer(opt =>
            {
                opt.DefaultPolicy.FailureRetryCount = 2;
                opt.DefaultPolicy.FailureRetryWaitTimes = null;
            });
            server.StartAsync(CancellationToken.None).Wait();
            server.Enqueue(() => FailingJob());
            Thread.Sleep(1500);
            InMemoryStorage storage = server.Pools[0].Options.Storage as InMemoryStorage;
            IWorkItemDefinition item = storage.Items.Values.FirstOrDefault(itm => itm.Data?.MethodName == nameof(FailingJob));
            Assert.NotNull(item);
            Assert.Equal(2, item.RetryCount);
            server.StopAsync(CancellationToken.None).Wait();
        }

        [Fact]
        public void MemoryClean_RemovesExpiredFailedJobs()
        {
            JobManGlobals.WorkServerOptions = new WorkServerOptions
            {
                FailedJobRetention = TimeSpan.FromMinutes(1),
                CompletedJobRetention = TimeSpan.FromMinutes(1)
            };
            JobManGlobals.Time = new TestTimeResolver(DateTimeOffset.UtcNow);
            JobManGlobals.LoggerFactory = NullLoggerFactory.Instance;

            InMemoryStorage storage = new InMemoryStorage();
            storage.ClearAll();
            IWorkItemDefinition failed = JobManGlobals.WorkServerOptions.WorkItemDefinitionFactory.Create(() => PoolAJob());
            storage.Set(failed);
            failed.Status = WorkItemStatus.Fail;
            failed.LastExecuteTime = JobManGlobals.Time.Now.AddMinutes(-5);
            storage.UpdateStatus(failed);

            storage.Clean();
            Assert.False(storage.Items.ContainsKey(failed.Id));
            JobManGlobals.Time = new DefaultTimeResolver();
        }

        [Fact]
        public void MemoryStorage_ListFiltersByPool()
        {
            JobManGlobals.WorkServerOptions = new WorkServerOptions();
            JobManGlobals.Time = new DefaultTimeResolver();
            JobManGlobals.LoggerFactory = NullLoggerFactory.Instance;

            InMemoryStorage storage = new InMemoryStorage();
            storage.ClearAll();

            IWorkItemDefinition poolA = JobManGlobals.WorkServerOptions.WorkItemDefinitionFactory.Create(() => PoolAJob(), poolName: "PoolA");
            IWorkItemDefinition poolB = JobManGlobals.WorkServerOptions.WorkItemDefinitionFactory.Create(() => PoolBJob(), poolName: "PoolB");
            storage.Set(poolA);
            storage.Set(poolB);

            IWorkItemDefinition[] listed = storage.List("PoolA", null, 0, 50);
            Assert.Single(listed);
            Assert.Equal(poolA.Id, listed[0].Id);
            Assert.Equal(1, storage.Count("PoolA", null));
            Assert.Equal(poolA.Id, storage.Get(poolA.Id).Id);
        }

        [Fact]
        public void MemoryStorage_CancelWaiting_DoesNotRun()
        {
            _invoked = new ConcurrentBag<string>();
            WorkServer server = CreateServer();
            IWorkItemDefinition item = JobManGlobals.WorkServerOptions.WorkItemDefinitionFactory.Create(() => PoolAJob(), TimeSpan.FromMinutes(5));
            server.Pools[0].Options.Storage.Set(item);

            Assert.True(server.Pools[0].Options.Storage.TryCancelWaiting(item.Id));
            Assert.Equal(WorkItemStatus.Canceled, server.Pools[0].Options.Storage.Get(item.Id).Status);

            server.StartAsync(CancellationToken.None).Wait();
            Thread.Sleep(800);
            Assert.DoesNotContain("PoolA", _invoked);
            server.StopAsync(CancellationToken.None).Wait();
        }

        [Fact]
        public void MemoryStorage_CancelEnqueuedOrProcessing_IsRejected()
        {
            JobManGlobals.WorkServerOptions = new WorkServerOptions();
            JobManGlobals.Time = new DefaultTimeResolver();
            JobManGlobals.LoggerFactory = NullLoggerFactory.Instance;

            InMemoryStorage storage = new InMemoryStorage();
            storage.ClearAll();
            IWorkItemDefinition waiting = JobManGlobals.WorkServerOptions.WorkItemDefinitionFactory.Create(() => PoolAJob());
            storage.Set(waiting);
            IWorkItemDefinition[] peeked = storage.PeekOrWait(1, WorkPoolOptions.POOL_DEFAULT, 10, CancellationToken.None);
            Assert.Single(peeked);
            Assert.Equal(WorkItemStatus.Enqueued, peeked[0].Status);
            Assert.False(storage.TryCancelWaiting(peeked[0].Id));

            peeked[0].Status = WorkItemStatus.Processing;
            storage.UpdateStatus(peeked[0]);
            Assert.False(storage.TryCancelWaiting(peeked[0].Id));
        }

        [Fact]
        public void MemoryStorage_RequeueCompletedFailCanceled_RunsAgain()
        {
            _invoked = new ConcurrentBag<string>();
            WorkServer server = CreateServer(opt =>
            {
                opt.DefaultPolicy.FailureRetryCount = 0;
            });
            InMemoryStorage storage = server.Pools[0].Options.Storage as InMemoryStorage;

            server.StartAsync(CancellationToken.None).Wait();
            server.Enqueue(() => PoolAJob());
            Thread.Sleep(1000);
            IWorkItemDefinition completed = storage.Items.Values.First(itm => itm.Data?.MethodName == nameof(PoolAJob));
            Assert.Equal(WorkItemStatus.Completed, completed.Status);
            long completedId = completed.Id;
            Assert.True(storage.TryRequeue(completedId));
            Thread.Sleep(1000);
            Assert.Equal(2, _invoked.Count(name => name == "PoolA"));
            Assert.Equal(completedId, storage.Get(completedId).Id);

            server.Enqueue(() => FailingJob());
            Thread.Sleep(1000);
            IWorkItemDefinition failed = storage.Items.Values.First(itm => itm.Data?.MethodName == nameof(FailingJob));
            Assert.Equal(WorkItemStatus.Fail, failed.Status);
            Assert.True(storage.TryRequeue(failed.Id));
            Thread.Sleep(1000);
            Assert.Equal(WorkItemStatus.Fail, storage.Get(failed.Id).Status);

            IWorkItemDefinition delayed = JobManGlobals.WorkServerOptions.WorkItemDefinitionFactory.Create(() => PoolBJob(), TimeSpan.FromMinutes(5));
            storage.Set(delayed);
            Assert.True(storage.TryCancelWaiting(delayed.Id));
            Assert.True(storage.TryRequeue(delayed.Id));
            Thread.Sleep(1000);
            Assert.Contains("PoolB", _invoked);
            server.StopAsync(CancellationToken.None).Wait();
        }

        [Fact]
        public void MemoryClean_RemovesExpiredCanceledJobs()
        {
            JobManGlobals.WorkServerOptions = new WorkServerOptions
            {
                CompletedJobRetention = TimeSpan.FromMinutes(1)
            };
            JobManGlobals.Time = new TestTimeResolver(DateTimeOffset.UtcNow);
            JobManGlobals.LoggerFactory = NullLoggerFactory.Instance;

            InMemoryStorage storage = new InMemoryStorage();
            storage.ClearAll();
            IWorkItemDefinition item = JobManGlobals.WorkServerOptions.WorkItemDefinitionFactory.Create(() => PoolAJob());
            storage.Set(item);
            Assert.True(storage.TryCancelWaiting(item.Id));
            IWorkItemDefinition canceled = storage.Items[item.Id];
            canceled.LastExecuteTime = JobManGlobals.Time.Now.AddMinutes(-5);

            storage.Clean();
            Assert.False(storage.Items.ContainsKey(item.Id));
            JobManGlobals.Time = new DefaultTimeResolver();
        }

        class ThrowingPreExecuteFilter : IJobExecutionFilter
        {
            public int Index { get; set; } = 1;
            public void PreExecute(IWorker worker, IWorkItem item) => throw new InvalidOperationException("pre");
            public void PostExecute(IWorker worker, IWorkItem item) { }
            public void Failure(IWorker worker, IWorkItem item, Exception ex, int retryCount, ref JobExecutionFilterFailureResult filterFailureResult) { }
        }
    }
}
