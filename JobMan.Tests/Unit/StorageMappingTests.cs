using JobMan.Storage.MemoryStorage;
using JobMan.Tests.Helpers;
using Microsoft.Extensions.Logging.Abstractions;
using System.Data;

namespace JobMan.Tests.Unit;

public class StorageMappingTests
{
    public StorageMappingTests()
    {
        TestGlobals.Reset();
    }

    [Theory]
    [InlineData(-4, 0, 0, 50)]
    [InlineData(3, 0, 3, 50)]
    [InlineData(0, 500, 0, 200)]
    [InlineData(2, 25, 2, 25)]
    public void NormalizeListRange_ClampsSkipAndTake(int skip, int take, int expectedSkip, int expectedTake)
    {
        StorageExtensions.NormalizeListRange(ref skip, ref take);
        Assert.Equal(expectedSkip, skip);
        Assert.Equal(expectedTake, take);
    }

    [Fact]
    public void MapToWorkItemDefinition_ReadsCoreColumns()
    {
        DataTable table = CreateTable();
        Guid schedule = Guid.NewGuid();
        table.Rows.Add(11L, schedule, 10, "Mailing", "0 1 * * *", "tag-a", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, 10, 15L, 2, "desc-a", null);
        using DataTableReader reader = table.CreateDataReader();
        Assert.True(reader.Read());
        IWorkItemDefinition mapped = reader.MapToWorkItemDefinition();
        Assert.Equal(11L, mapped.Id);
        Assert.Equal(schedule, mapped.Schedule);
        Assert.Equal("Mailing", mapped.Pool);
        Assert.Equal("0 1 * * *", mapped.Cron);
        Assert.Equal("tag-a", mapped.Tag);
        Assert.Equal("desc-a", mapped.Description);
        Assert.Equal(2, mapped.RetryCount);
        Assert.Equal(15L, mapped.ProcessTimeMs);
    }

    [Fact]
    public void MapToWorkItemDefinitions_MarksCorruptDataAsFail()
    {
        InMemoryStorage storage = new InMemoryStorage();
        storage.ClearAll();
        IWorkItemDefinition item = JobManGlobals.WorkServerOptions.WorkItemDefinitionFactory.Create(() => StorageTestJobs.SampleJob());
        storage.Set(item);
        DataTable table = CreateTable();
        table.Rows.Add(item.Id, Guid.Empty, 10, "Default", null, null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, 14, 0L, 0, null, "{bad-json");
        using DataTableReader reader = table.CreateDataReader();
        IWorkItemDefinition[] mapped = reader.MapToWorkItemDefinitions(storage, NullLogger.Instance);
        Assert.Empty(mapped);
        Assert.Equal(WorkItemStatus.Fail, storage.Get(item.Id).Status);
    }

    [Fact]
    public void MapToWorkItemDefinitionReadOnly_ReturnsPartialRowWhenDataIsCorrupt()
    {
        DataTable table = CreateTable();
        table.Rows.Add(5L, Guid.Empty, 10, "Default", null, "t", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, 10, 0L, 0, "keep", "{bad-json");
        using DataTableReader reader = table.CreateDataReader();
        Assert.True(reader.Read());
        IWorkItemDefinition mapped = reader.MapToWorkItemDefinitionReadOnly(NullLogger.Instance);
        Assert.NotNull(mapped);
        Assert.Equal(5L, mapped.Id);
        Assert.Equal("keep", mapped.Description);
        Assert.Null(mapped.Data);
    }

    [Fact]
    public void GetField_ReturnsDefaultForMissingAndDbNull()
    {
        DataTable table = new DataTable();
        table.Columns.Add("Name", typeof(string));
        table.Rows.Add(DBNull.Value);
        using DataTableReader reader = table.CreateDataReader();
        Assert.True(reader.Read());
        Assert.Null(reader.GetField<string>("Name"));
        Assert.Throws<ArgumentException>(() => reader.GetField<string>("Missing"));
        Assert.Throws<ArgumentException>(() => reader.GetField<string>("Missing", true));
    }

    static DataTable CreateTable()
    {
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
        return table;
    }
}
