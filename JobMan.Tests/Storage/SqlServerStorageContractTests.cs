using JobMan.Storage.SqlServer;
using JobMan.Tests.Helpers;
using JobMan.Tests.Mock;
using Microsoft.Extensions.Logging.Abstractions;

namespace JobMan.Tests.Storage;

public class SqlServerStorageContractTests : StorageContractTests
{
    readonly string connectionString = TestConfiguration.GetConnectionString("SqlServer");
    readonly SqlServerNativeStorage storage;

    public SqlServerStorageContractTests()
    {
        if (string.IsNullOrWhiteSpace(this.connectionString))
            return;
        JobManGlobals.LoggerFactory = NullLoggerFactory.Instance;
        JobManGlobals.WorkServerOptions = new WorkServerOptions();
        JobManGlobals.Time = new JobMan.Factories.DefaultTimeResolver();
        this.storage = new SqlServerNativeStorage(this.connectionString);
    }

    protected override IWorkItemStorage Storage => this.storage;
    protected override bool IsAvailable => this.storage != null;
    protected override string UnavailableReason => "SQL Server connection string is not available.";
    protected override bool SupportsInterruptedRecovery => true;

    protected override void ClearStorage()
    {
        this.storage.ExecuteNonQuery("truncate table jm_jobs");
        this.storage.Schedules.Clear();
    }

    [SkippableFact]
    public void SingleRun_SurvivesNewStorageInstance()
    {
        this.RequireStorage();
        IWorkItemDefinition item = this.CreateJob();
        this.Storage.Set(item);
        using SqlServerNativeStorage reopened = new SqlServerNativeStorage(this.connectionString);
        IWorkItemDefinition loaded = reopened.Get(item.Id);
        Assert.NotNull(loaded);
        Assert.Equal(item.Id, loaded.Id);
        Assert.Equal(WorkItemStatus.WaitingProcess, loaded.Status);
    }

    [SkippableFact]
    public void RecurrentRun_IsNotReloadedByNewStorageInstance()
    {
        this.RequireStorage();
        TestTimeResolver clock = new TestTimeResolver(DateTimeOffset.UtcNow);
        JobManGlobals.Time = clock;
        IWorkItemDefinition schedule = JobManGlobals.WorkServerOptions.WorkItemDefinitionFactory.Create(() => StorageTestJobs.SampleJob(), cronExpression: "*/1 * * * *");
        schedule.NextExecuteTime = clock.Now.AddMinutes(-1);
        this.Storage.Set(schedule);
        using SqlServerNativeStorage reopened = new SqlServerNativeStorage(this.connectionString);
        using CancellationTokenSource cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        IWorkItemDefinition[] peeked = reopened.PeekOrWait(10, WorkPoolOptions.POOL_DEFAULT, 0, cancellation.Token);
        Assert.Empty(peeked);
    }
}
