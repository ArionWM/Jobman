using JobMan.Storage.SqlServer;

namespace JobMan.Tests;

public class SqlServerNativeStorageTests : StorageTestBase<DbFixture>
{
    string connectionString;

    public SqlServerNativeStorageTests(DbFixture fixture) : base(fixture)
    {
        this.connectionString = TestConfiguration.GetConnectionString("SqlServer");
        if (string.IsNullOrWhiteSpace(this.connectionString))
            return;

        this.fixture.Storage = new SqlServerNativeStorage(this.connectionString);
    }

    protected override void ClearData(IWorkItemStorage storage)
    {
        SqlServerNativeStorage sqlStorage = (SqlServerNativeStorage)storage;
        sqlStorage.ExecuteNonQuery("truncate table jm_jobs");
    }
}
