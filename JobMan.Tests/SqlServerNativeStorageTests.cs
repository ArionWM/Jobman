using JobMan.Storage.SqlServer;
using Microsoft.Extensions.Logging.Abstractions;

namespace JobMan.Tests;

public class SqlServerNativeStorageTests : StorageTestBase<DbFixture>
{
    string connectionString;

    public SqlServerNativeStorageTests(DbFixture fixture) : base(fixture)
    {
        this.connectionString = TestConfiguration.GetConnectionString("SqlServer");
        if (string.IsNullOrWhiteSpace(this.connectionString))
            return;

        JobManGlobals.LoggerFactory = NullLoggerFactory.Instance;
        this.fixture.Storage = new SqlServerNativeStorage(this.connectionString);
    }

    protected override void ClearData(IWorkItemStorage storage)
    {
        SqlServerNativeStorage sqlStorage = (SqlServerNativeStorage)storage;
        sqlStorage.ExecuteNonQuery("truncate table jm_jobs");
    }

    bool HasStorage()
    {
        return this.fixture.Storage != null;
    }

    IWorkItemDefinition CreateJob(string poolName)
    {
        return JobManGlobals.WorkServerOptions.WorkItemDefinitionFactory.Create(() => DbTestSampleAction1(), poolName: poolName);
    }

    [Fact]
    public void ListFiltersByPool()
    {
        if (!this.HasStorage())
            return;

        this.ClearData(this.fixture.Storage);
        IWorkItemDefinition poolA = this.CreateJob("PoolA");
        IWorkItemDefinition poolB = this.CreateJob("PoolB");
        this.fixture.Storage.Set(poolA);
        this.fixture.Storage.Set(poolB);

        IWorkItemDefinition[] listed = this.fixture.Storage.List("PoolA", null, 0, 50);
        Assert.Single(listed);
        Assert.Equal(poolA.Id, listed[0].Id);
        Assert.Equal(1, this.fixture.Storage.Count("PoolA", null));
        Assert.Equal(poolA.Id, this.fixture.Storage.Get(poolA.Id).Id);
    }

    [Fact]
    public void CancelWaitingAndRejectClaimed()
    {
        if (!this.HasStorage())
            return;

        this.ClearData(this.fixture.Storage);
        IWorkItemDefinition waiting = this.CreateJob("Default");
        this.fixture.Storage.Set(waiting);
        Assert.True(this.fixture.Storage.TryCancelWaiting(waiting.Id));
        Assert.Equal(WorkItemStatus.Canceled, this.fixture.Storage.Get(waiting.Id).Status);

        IWorkItemDefinition claimed = this.CreateJob("Default");
        this.fixture.Storage.Set(claimed);
        Assert.True(this.fixture.Storage.TryClaimWaitingItem(claimed.Id));
        Assert.False(this.fixture.Storage.TryCancelWaiting(claimed.Id));
    }

    [Fact]
    public void RequeueCompletedFailCanceled()
    {
        if (!this.HasStorage())
            return;

        this.ClearData(this.fixture.Storage);
        IWorkItemDefinition completed = this.CreateJob("Default");
        this.fixture.Storage.Set(completed);
        completed.Status = WorkItemStatus.Completed;
        completed.LastExecuteTime = JobManGlobals.Time.Now;
        this.fixture.Storage.UpdateStatus(completed);
        Assert.True(this.fixture.Storage.TryRequeue(completed.Id));
        Assert.Equal(WorkItemStatus.WaitingProcess, this.fixture.Storage.Get(completed.Id).Status);
        Assert.Equal(completed.Id, this.fixture.Storage.Get(completed.Id).Id);

        IWorkItemDefinition failed = this.CreateJob("Default");
        this.fixture.Storage.Set(failed);
        failed.Status = WorkItemStatus.Fail;
        failed.LastExecuteTime = JobManGlobals.Time.Now;
        this.fixture.Storage.UpdateStatus(failed);
        Assert.True(this.fixture.Storage.TryRequeue(failed.Id));

        IWorkItemDefinition canceled = this.CreateJob("Default");
        this.fixture.Storage.Set(canceled);
        Assert.True(this.fixture.Storage.TryCancelWaiting(canceled.Id));
        Assert.True(this.fixture.Storage.TryRequeue(canceled.Id));
        Assert.False(this.fixture.Storage.TryRequeue(canceled.Id));
    }
}
