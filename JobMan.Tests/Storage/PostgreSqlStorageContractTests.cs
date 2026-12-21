using JobMan.Storage.PostgreSql;
using JobMan.Tests.Helpers;
using Microsoft.Extensions.Logging.Abstractions;

namespace JobMan.Tests.Storage;

public class PostgreSqlStorageContractTests : StorageContractTests
{
    readonly string connectionString = TestConfiguration.GetConnectionString("PostgreSql");
    readonly PostgreSqlNativeStorage storage;

    public PostgreSqlStorageContractTests()
    {
        if (string.IsNullOrWhiteSpace(this.connectionString))
            return;
        JobManGlobals.LoggerFactory = NullLoggerFactory.Instance;
        JobManGlobals.WorkServerOptions = new WorkServerOptions();
        JobManGlobals.Time = new JobMan.Factories.DefaultTimeResolver();
        this.storage = new PostgreSqlNativeStorage(this.connectionString);
    }

    protected override IWorkItemStorage Storage => this.storage;
    protected override bool IsAvailable => this.storage != null;
    protected override string UnavailableReason => "PostgreSQL connection string is not available.";
    protected override bool SupportsInterruptedRecovery => true;

    protected override void ClearStorage()
    {
        this.storage.ExecuteNonQuery("truncate table public.jm_jobs");
        this.storage.Schedules.Clear();
    }
}
