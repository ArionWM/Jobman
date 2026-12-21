using JobMan.Storage.MemoryStorage;
using JobMan.Tests.Helpers;

namespace JobMan.Tests.Storage;

public class MemoryStorageContractTests : StorageContractTests
{
    readonly InMemoryStorage storage = new InMemoryStorage();

    public MemoryStorageContractTests()
    {
        TestGlobals.Reset();
        this.storage.ClearAll();
    }

    protected override IWorkItemStorage Storage => this.storage;
    protected override bool IsAvailable => true;
    protected override string UnavailableReason => null;
    protected override bool SupportsInterruptedRecovery => false;

    protected override void ClearStorage()
    {
        this.storage.ClearAll();
    }
}
