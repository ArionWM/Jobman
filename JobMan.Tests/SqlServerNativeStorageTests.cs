using JobMan.Storage.SqlServer;
using System;

namespace JobMan.Tests;

public class SqlServerNativeStorageTests : StorageTestBase<DbFixture>
{
    string connectionString;

    public SqlServerNativeStorageTests(DbFixture fixture) : base(fixture)
    {
        this.connectionString = Environment.GetEnvironmentVariable("JOBMAN_SQLSERVER");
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
