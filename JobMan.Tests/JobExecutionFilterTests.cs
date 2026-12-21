using JobMan.Tests.Helpers;

namespace JobMan.Tests
{
#pragma warning disable xUnit1013
    public class JobExecutionFilterTests
    {
        public class TestException : Exception
        {
            public TestException(string message) : base(message)
            {
            }
        }

        internal class JobExecutionFilter : IJobExecutionFilter
        {
            public int Index { get; set; } = 200;
            public int PreCount;
            public int PostCount;
            public int FailCount;
            public IWorkItem LastWorkItem { get; set; }

            public void Failure(IWorker worker, IWorkItem item, Exception ex, int retryCount, ref JobExecutionFilterFailureResult filterFailureResult)
            {
                this.LastWorkItem = item;
                Interlocked.Increment(ref this.FailCount);
            }

            public void PostExecute(IWorker worker, IWorkItem item)
            {
                this.LastWorkItem = item;
                Interlocked.Increment(ref this.PostCount);
            }

            public void PreExecute(IWorker worker, IWorkItem item)
            {
                this.LastWorkItem = item;
                Interlocked.Increment(ref this.PreCount);
            }
        }

        public static void SampleFailureAction1(string message)
        {
            throw new TestException(message);
        }

        public static void SampleSuccessAction1()
        {
        }

        [Fact]
        public async Task Filter_FailurePath_IncrementsRetryAndInvokesFailure()
        {
            JobExecutionFilter filter = new JobExecutionFilter();
            using TestServerHost host = TestServerHost.Create(opt =>
            {
                opt.DefaultPolicy.FailureRetryCount = 4;
                opt.DefaultPolicy.FailureRetryWaitTimes = new int[] { 50 };
                opt.JobExecutionFilter.Add(filter);
            });
            host.Server.Pools[0].Options.IdlePeriod = TimeSpan.FromMilliseconds(50);
            JobManGlobals.Time = new JobMan.Factories.DefaultTimeResolver();
            await host.Server.StartAsync(CancellationToken.None);
            host.Server.Enqueue(() => SampleFailureAction1("Exception1"));
            TestWait.Until(() => filter.PreCount >= 4 && filter.FailCount >= 4, 10000);
            Assert.True(filter.PreCount >= 4, "PreExecute count: " + filter.PreCount);
            Assert.True(filter.FailCount >= 4, "Failure count: " + filter.FailCount);
            Assert.Equal(0, filter.PostCount);
            Assert.True(filter.LastWorkItem.Definition.RetryCount >= 4);
        }

        [Fact]
        public async Task Filter_SuccessPath_InvokesPreAndPostExecute()
        {
            JobExecutionFilter filter = new JobExecutionFilter();
            using TestServerHost host = TestServerHost.Create(opt =>
            {
                opt.DefaultPolicy.FailureRetryCount = 0;
                opt.JobExecutionFilter.Add(filter);
            });
            await host.Server.StartAsync(CancellationToken.None);
            host.Server.Enqueue(() => SampleSuccessAction1());
            TestWait.Until(() => filter.PostCount > 0);
            Assert.Equal(1, filter.PreCount);
            Assert.Equal(1, filter.PostCount);
            Assert.Equal(0, filter.FailCount);
        }
    }
#pragma warning restore xUnit1013
}
