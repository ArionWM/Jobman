using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace JobMan.Tests
{
    public class SqLiteNativeStorageTests : StorageTestBase<DbFixture>
    {
        string connectionString;
        public SqLiteNativeStorageTests(DbFixture fixture) : base(fixture)
        {
        }

        protected override void ClearData(IWorkItemStorage storage)
        {
            throw new NotImplementedException();
        }
    }
}
